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
                SqlThunderstormConfiguration before = Current;
                SqlThunderstormConfiguration current = update(before);
                // An update that returns the same instance (a refused change) writes nothing
                if (!ReferenceEquals(current, before))
                {
                    WriteFile(MapPasswords(current, Encrypt));
                    _current = current;
                    logger.LogInformation("Configuration saved to {FilePath}", _filePath);
                }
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
            SqlThunderstormConfiguration completed = Complete(stored);

            // Users is null when the file has none, despite its non-nullable type (required is off when reading)
            // ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract, ConstantNullCoalescingCondition
            int droppedAccounts = (stored.Users?.Length ?? 0) - completed.Users.Length;
            if (droppedAccounts > 0)
            {
                logger.LogWarning("{Count} account(s) of {FilePath} ignored: Id, Username, PasswordHash, SecurityStamp and ConcurrencyStamp are all required. {State}",
                    droppedAccounts, _filePath, completed.Users.Length == 0 ? "No account is left: the application is PUBLIC." : "");
            }

            return MapPasswords(completed, Decrypt);
        }

        private SqlThunderstormConfiguration Seed()
        {
            SqlThunderstormConfiguration fromSettings = Complete(
                configuration.GetSection("SqlThunderstorm").Get<SqlThunderstormConfiguration>() ?? Empty());
            // Accounts are only created in Settings > Users, never by configuration or environment variables
            SqlThunderstormConfiguration seed = new() { Groups = fromSettings.Groups, Users = [] };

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
            return new SqlThunderstormConfiguration { Groups = [], Users = [] };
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
        /// An account without id, name, hash or stamps (typed by hand) is dropped, with a warning. A missing Engine is already <see cref="SqlThunderstorm.Domain.Entities.DatabaseEngine.SqlServer"/> (value 0).
        /// </summary>
        // The lists are null when the file or the section leaves them out, despite their non-nullable types
        // ReSharper disable ConstantNullCoalescingCondition
        private static SqlThunderstormConfiguration Complete(SqlThunderstormConfiguration source)
        {
            SqlThunderstormConfiguration result = new()
            {
                Groups = (source.Groups).Select(group => new GroupConfiguration
                {
                    Name = group.Name,
                    Environments = (group.Environments).Select(environment => new EnvironmentConfiguration
                    {
                        Name = environment.Name,
                        Servers = (environment.Servers).Select(server => new ServerConfiguration
                        {
                            Engine = server.Engine,
                            HostName = server.HostName,
                            Port = server.Port,
                            DefaultUserName = server.DefaultUserName,
                            DefaultPassword = server.DefaultPassword,
                            Databases = server.Databases
                        }).ToArray()
                    }).ToArray()
                }).ToArray(),
                Users = (source.Users)
                    .Where(user => !string.IsNullOrEmpty(user.Id)
                        && !string.IsNullOrWhiteSpace(user.Username)
                        && !string.IsNullOrEmpty(user.PasswordHash)
                        && !string.IsNullOrEmpty(user.SecurityStamp)
                        && !string.IsNullOrEmpty(user.ConcurrencyStamp))
                    .ToArray()
            };

            return result;
        }
        // ReSharper restore ConstantNullCoalescingCondition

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
                }).ToArray(),
                // Login accounts keep their hash as is: it is not reversible, so there is nothing to encrypt
                Users = source.Users
            };

            return result;
        }
    }
}
