using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.Settings;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Converts between a stored environment and its edit form. Passwords are never sent to the
    /// browser: the form carries an encrypted token of the current password instead, and a password
    /// field left empty means "keep the current one".
    /// </summary>
    public sealed class SettingsFormMapper(IDataProtectionProvider dataProtectionProvider)
    {
        private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("SqlThunderstorm.Settings.PasswordToken");

        public EnvironmentForm ToForm(EnvironmentConfiguration environment)
        {
            EnvironmentForm form = new()
            {
                Name = environment.Name,
                Servers = environment.Servers.Select(server => new ServerForm
                {
                    Engine = server.Engine,
                    HostName = server.HostName,
                    Port = server.Port,
                    DefaultUserName = server.DefaultUserName,
                    DefaultPassword = null,
                    DefaultPasswordToken = Protect(server.DefaultPassword),
                    ClearDefaultPassword = false,
                    ServiceName = null,
                    Databases = server.Databases.Select(database => new DatabaseForm
                    {
                        Name = database.Name,
                        Username = database.Username,
                        Password = null,
                        PasswordToken = Protect(database.Password),
                        ClearPassword = false
                    }).ToList()
                }).ToList()
            };

            return form;
        }

        /// <summary>
        /// Folds typed passwords and "clear" checkboxes into tokens so the form can be re-rendered
        /// (after adding/removing a row or a validation error) without losing or exposing passwords.
        /// </summary>
        public EnvironmentForm Normalize(EnvironmentForm environment)
        {
            EnvironmentForm normalized = environment with
            {
                Servers = environment.Servers.Select(server => server with
                {
                    DefaultPassword = null,
                    DefaultPasswordToken = MergeToken(server.DefaultPassword, server.DefaultPasswordToken, server.ClearDefaultPassword),
                    ClearDefaultPassword = false,
                    Databases = server.Databases.Select(database => database with
                    {
                        Password = null,
                        PasswordToken = MergeToken(database.Password, database.PasswordToken, database.ClearPassword),
                        ClearPassword = false
                    }).ToList()
                }).ToList()
            };

            return normalized;
        }

        public EnvironmentConfiguration ToConfiguration(EnvironmentForm environment)
        {
            EnvironmentForm normalized = Normalize(environment);

            EnvironmentConfiguration configuration = new()
            {
                Name = normalized.Name.Trim(),
                Servers = normalized.Servers.Select(server => new ServerConfiguration
                {
                    Engine = server.Engine,
                    HostName = server.HostName.Trim(),
                    Port = server.Port,
                    DefaultUserName = EmptyToNull(server.DefaultUserName),
                    DefaultPassword = Unprotect(server.DefaultPasswordToken),
                    Databases = server.Databases.Select(database => new DatabaseConfiguration
                    {
                        Name = database.Name.Trim(),
                        Username = EmptyToNull(database.Username),
                        Password = Unprotect(database.PasswordToken)
                    }).ToArray()
                }).ToArray()
            };

            return configuration;
        }

        /// <summary>
        /// The server as the form currently describes it, with the password that a save would store: the typed one
        /// (even if not saved yet), else the current one, none if "clear" is ticked. Used to list its databases.
        /// </summary>
        public Server ToServer(ServerForm server)
        {
            string? password;

            if (server.ClearDefaultPassword)
            {
                password = null;
            }
            else if (!string.IsNullOrEmpty(server.DefaultPassword))
            {
                password = server.DefaultPassword;
            }
            else
            {
                password = Unprotect(server.DefaultPasswordToken);
            }

            Server domainServer = new()
            {
                Engine = server.Engine,
                // Null when the field was left empty (model binding), despite the declaration
                HostName = string.IsNullOrWhiteSpace(server.HostName) ? "" : server.HostName.Trim(),
                Port = server.Port,
                DefaultUserName = EmptyToNull(server.DefaultUserName),
                DefaultPassword = password
            };

            return domainServer;
        }

        private string? MergeToken(string? typedPassword, string? currentToken, bool clear)
        {
            string? token;

            if (clear)
            {
                token = null;
            }
            else if (!string.IsNullOrEmpty(typedPassword))
            {
                token = _protector.Protect(typedPassword);
            }
            else
            {
                token = EmptyToNull(currentToken);
            }

            return token;
        }

        private string? Protect(string? password)
        {
            string? token = string.IsNullOrEmpty(password) ? null : _protector.Protect(password);

            return token;
        }

        private string? Unprotect(string? token)
        {
            string? password = null;

            if (!string.IsNullOrEmpty(token))
            {
                try
                {
                    password = _protector.Unprotect(token);
                }
                catch (CryptographicException)
                {
                    password = null;
                }
            }

            return password;
        }

        private static string? EmptyToNull(string? value)
        {
            string? result = string.IsNullOrWhiteSpace(value) ? null : value.Trim();

            return result;
        }
    }
}
