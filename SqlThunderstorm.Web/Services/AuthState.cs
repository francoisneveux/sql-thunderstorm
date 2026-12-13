namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Whether the login applies: as soon as Settings &gt; Users holds one account. Read from the configuration store on
    /// each call, so creating the first account takes effect without restart (a hand edit of the file needs a restart:
    /// the store does not re-read it).
    /// </summary>
    public class AuthState(ISqlThunderstormConfigurationStore configurationStore)
    {
        public bool IsEnabled => configurationStore.Current.Users.Length > 0;
    }
}
