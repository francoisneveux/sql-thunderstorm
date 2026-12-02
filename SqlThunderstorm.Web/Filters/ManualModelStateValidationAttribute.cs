namespace SqlThunderstorm.Web.Filters
{
    /// <summary>
    /// Opts a controller or action out of <see cref="ValidateModelStateAttribute"/>: the action
    /// checks <c>ModelState</c> itself, typically to redisplay an MVC form with its errors.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class ManualModelStateValidationAttribute : Attribute
    {
    }
}
