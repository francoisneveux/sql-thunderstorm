namespace SqlThunderstorm.Web.Services
{
    /// <summary>An import that cannot be done (bad URL, invalid archive, no script, too large…): its message is shown to the user.</summary>
    /// <remarks>Answered with a 400 by <see cref="Middleware.ExceptionHandlingMiddleware"/>.</remarks>
    public sealed class ScriptImportException(string message, Exception? innerException = null) : Exception(message, innerException);
}
