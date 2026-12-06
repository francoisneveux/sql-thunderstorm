using Microsoft.AspNetCore.DataProtection;
using SqlThunderstorm.Web.Models.Configuration;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Stores the configuration in a JSON file (default <c>data/sqlthunderstorm.config.json</c> under the
    /// content root, overridable with <c>SqlThunderstorm:ConfigPath</c>). On first start the file is seeded
    /// from the <c>SqlThunderstorm</c> configuration section. Passwords are written encrypted with
    /// ASP.NET Core Data Protection (<c>enc:</c> prefix); a plain value typed by hand in the file is
    /// accepted and encrypted on the next save.
    /// </summary>
    public sealed class JsonSqlThunderstormConfigurationStore(
        IConfiguration configuration,
        IHostEnvironment hostEnvironment,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<JsonSqlThunderstormConfigurationStore> logger) : ISqlThunderstormConfigurationStore, IDisposable
    {
        private const string EncryptedPrefix = "enc:";
        private const string DefaultFilePath = "data/sqlthunderstorm.config.json";

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() },
            // The models are "required" for the code that builds them, but the file omits null values
            // (WhenWritingNull) and may lack a property (Engine of an older file): read them as optional,
            // Complete fills what is missing.
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { MakePropertiesOptional } }
        };

        private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("SqlThunderstorm.Configuration.Password");
        private readonly string _filePath = Path.GetFullPath(
            configuration["SqlThunderstorm:ConfigPath"] ?? DefaultFilePath,
            hostEnvironment.ContentRootPath);
        private readonly Lock _loadLock = new();
        private readonly SemaphoreSlim _saveLock = new(1, 1);
        private volatile SqlThunderstormConfiguration? _current;

        public string FilePath => _filePath;

        public SqlThunderstormConfiguration Current => _current ?? Load();

        public async Task UpdateAsync(Func<SqlThunderstormConfiguration, SqlThunderstormConfiguration> update, CancellationToken cancellationToken)
        {
            await _saveLock.WaitAsync(cancellationToken);
            try
            {
                SqlThunderstormConfiguration current = update(Current);
                WriteFile(MapPasswords(current, Encrypt));
                _current = current;
                logger.LogInformation("Configuration saved to {FilePath}", _filePath);
            }
            finally
            {
                _saveLock.Release();
            }
        }

        public void Dispose()
        {
            _saveLock.Dispose();
        }

        private SqlThunderstormConfiguration Load()
        {
            SqlThunderstormConfiguration current;

            lock (_loadLock)
            {
                current = _current ?? (File.Exists(_filePath) ? ReadFile() : Seed());
                _current = current;
            }

            return current;
        }

        private SqlThunderstormConfiguration ReadFile()
        {
            SqlThunderstormConfiguration stored;

            try
            {
                string json = File.ReadAllText(_filePath);
                stored = JsonSerializer.Deserialize<SqlThunderstormConfiguration>(json, SerializerOptions) ?? Empty();
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"The configuration file '{_filePath}' is not valid: {ex.Message}", ex);
            }

            logger.LogInformation("Configuration loaded from {FilePath}", _filePath);

            return MapPasswords(Complete(stored), Decrypt);
        }

        private SqlThunderstormConfiguration Seed()
        {
            SqlThunderstormConfiguration seed = Complete(
                configuration.GetSection("SqlThunderstorm").Get<SqlThunderstormConfiguration>() ?? Empty());

            try
            {
                WriteFile(MapPasswords(seed, Encrypt));
                logger.LogInformation("Configuration file {FilePath} created from application settings", _filePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Configuration file {FilePath} could not be created; changes will not be persisted until it is writable", _filePath);
            }

            return seed;
        }

        private void WriteFile(SqlThunderstormConfiguration encrypted)
        {
            string? directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = $"{_filePath}.tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(encrypted, SerializerOptions));
            File.Move(tempPath, _filePath, overwrite: true);
        }

        private string? Encrypt(string? value)
        {
            string? result = string.IsNullOrEmpty(value)
                ? null
                : $"{EncryptedPrefix}{_protector.Protect(value)}";

            return result;
        }

        private string? Decrypt(string? value)
        {
            string? result = string.IsNullOrEmpty(value) ? null : value;

            if (result is not null && result.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
            {
                try
                {
                    result = _protector.Unprotect(result[EncryptedPrefix.Length..]);
                }
                catch (CryptographicException ex)
                {
                    logger.LogWarning(ex, "A stored password could not be decrypted (Data Protection keys lost or changed); it has been cleared");
                    result = null;
                }
            }

            return result;
        }

        private static SqlThunderstormConfiguration Empty()
        {
            return new SqlThunderstormConfiguration { Groups = [] };
        }

        private static void MakePropertiesOptional(JsonTypeInfo typeInfo)
        {
            foreach (JsonPropertyInfo property in typeInfo.Properties)
            {
                property.IsRequired = false;
            }
        }

        /// <summary>
        /// Replaces the lists the JSON file or the configuration section left out (null despite the
        /// non-nullable types: neither the deserializer nor the binder runs the constructor checks) with empty ones.
        /// A missing Engine is already <see cref="Domain.Entities.DatabaseEngine.SqlServer"/> (value 0).
        /// </summary>
        private static SqlThunderstormConfiguration Complete(SqlThunderstormConfiguration source)
        {
            SqlThunderstormConfiguration result = new()
            {
                Groups = (source.Groups ?? []).Select(group => new GroupConfiguration
                {
                    Name = group.Name,
                    Environments = (group.Environments ?? []).Select(environment => new EnvironmentConfiguration
                    {
                        Name = environment.Name,
                        Servers = (environment.Servers ?? []).Select(server => new ServerConfiguration
                        {
                            Engine = server.Engine,
                            HostName = server.HostName,
                            Port = server.Port,
                            DefaultUserName = server.DefaultUserName,
                            DefaultPassword = server.DefaultPassword,
                            Databases = server.Databases ?? []
                        }).ToArray()
                    }).ToArray()
                }).ToArray()
            };

            return result;
        }

        private static SqlThunderstormConfiguration MapPasswords(SqlThunderstormConfiguration source, Func<string?, string?> map)
        {
            SqlThunderstormConfiguration result = new()
            {
                Groups = source.Groups.Select(group => new GroupConfiguration
                {
                    Name = group.Name,
                    Environments = group.Environments.Select(environment => new EnvironmentConfiguration
                    {
                        Name = environment.Name,
                        Servers = environment.Servers.Select(server => new ServerConfiguration
                        {
                            Engine = server.Engine,
                            HostName = server.HostName,
                            Port = server.Port,
                            DefaultUserName = server.DefaultUserName,
                            DefaultPassword = map(server.DefaultPassword),
                            Databases = server.Databases.Select(database => new DatabaseConfiguration
                            {
                                Name = database.Name,
                                Username = database.Username,
                                Password = map(database.Password)
                            }).ToArray()
                        }).ToArray()
                    }).ToArray()
                }).ToArray()
            };

            return result;
        }
    }
}
