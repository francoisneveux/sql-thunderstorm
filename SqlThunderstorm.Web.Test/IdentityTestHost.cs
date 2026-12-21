using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// ASP.NET Core Identity as the application registers it (<see cref="AccountServices.AddAccounts"/>), over an
    /// in-memory configuration store: the real UserManager, SignInManager, validators and lockout.
    /// </summary>
    public sealed class IdentityTestHost : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly IServiceScope _scope;

        public IdentityTestHost(params UserConfiguration[] users)
        {
            Store = new InMemoryConfigurationStore(new SqlThunderstormConfiguration { Groups = [], Users = users });
            ServiceCollection services = new();
            services.AddLogging();
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddSingleton<ISqlThunderstormConfigurationStore>(Store);
            services.AddAuthentication();
            services.AddAccounts(new ConfigurationBuilder().Build());
            _provider = services.BuildServiceProvider();
            _scope = _provider.CreateScope();
            _scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = _scope.ServiceProvider };
        }

        public InMemoryConfigurationStore Store { get; }

        public UserManager<AppUser> Users => _scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        public LoginValidator Login => _scope.ServiceProvider.GetRequiredService<LoginValidator>();

        public PasskeyService Passkeys => _scope.ServiceProvider.GetRequiredService<PasskeyService>();

        /// <summary>Another request: its own scope (UserManager, SignInManager), as two parallel HTTP requests have.</summary>
        public Scope NewScope()
        {
            return new Scope(_provider.CreateScope());
        }

        public sealed class Scope(IServiceScope scope) : IDisposable
        {
            public LoginValidator Login
            {
                get
                {
                    scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext ??= new DefaultHttpContext { RequestServices = scope.ServiceProvider };

                    return scope.ServiceProvider.GetRequiredService<LoginValidator>();
                }
            }

            public void Dispose()
            {
                scope.Dispose();
            }
        }

        public void Dispose()
        {
            _scope.Dispose();
            _provider.Dispose();
        }
    }
}
