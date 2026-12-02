using Microsoft.AspNetCore.DataProtection;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.Settings;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary><see cref="SettingsFormMapper.ToServer"/>: the credentials "Browse" connects with.</summary>
    public class SettingsFormMapperTests
    {
        private readonly SettingsFormMapper _mapper = new SettingsFormMapper(new EphemeralDataProtectionProvider());

        /// <summary>The form of a stored server whose password is "stored-password" (carried as a token).</summary>
        private ServerForm StoredServer()
        {
            EnvironmentConfiguration environment = new()
            {
                Name = "Dev",
                Servers =
                [
                    new ServerConfiguration
                    {
                        Engine = DatabaseEngine.PostgreSql,
                        HostName = "pg01",
                        Port = 5432,
                        DefaultUserName = "sqlthunderstorm",
                        DefaultPassword = "stored-password",
                        Databases = [new DatabaseConfiguration { Name = "app", Username = null, Password = null }]
                    }
                ]
            };

            return _mapper.ToForm(environment).Servers[0];
        }

        [Fact]
        public void ToServer_UsesTheStoredPasswordWhenNoneIsTyped()
        {
            Server server = _mapper.ToServer(StoredServer());

            Assert.Equal(DatabaseEngine.PostgreSql, server.Engine);
            Assert.Equal("pg01", server.HostName);
            Assert.Equal(5432, server.Port);
            Assert.Equal("sqlthunderstorm", server.DefaultUserName);
            Assert.Equal("stored-password", server.DefaultPassword);
        }

        [Fact]
        public void ToServer_UsesTheTypedPasswordBeforeItIsSaved()
        {
            Server server = _mapper.ToServer(StoredServer() with { DefaultPassword = "typed-password", HostName = " pg02 " });

            Assert.Equal("typed-password", server.DefaultPassword);
            Assert.Equal("pg02", server.HostName);
        }

        [Fact]
        public void ToServer_UsesNoPasswordWhenClearIsTicked()
        {
            Server server = _mapper.ToServer(StoredServer() with { ClearDefaultPassword = true });

            Assert.Null(server.DefaultPassword);
        }

        [Fact]
        public void Normalize_KeepsATypedPasswordForTheNextPost()
        {
            ServerForm typed = StoredServer() with { DefaultPassword = "typed-password" };
            EnvironmentForm environment = new() { Name = "Dev", Servers = [typed] };

            ServerForm normalized = _mapper.Normalize(environment).Servers[0];

            Assert.Null(normalized.DefaultPassword);
            Assert.Equal("typed-password", _mapper.ToServer(normalized).DefaultPassword);
        }
    }
}
