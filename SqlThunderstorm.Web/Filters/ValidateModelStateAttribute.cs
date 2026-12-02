using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace SqlThunderstorm.Web.Filters
{
    /// <summary>
    /// Global validation filter for both API and MVC controllers.
    /// Automatically validates ModelState and returns appropriate responses.
    /// For API controllers: Returns BadRequest with validation errors.
    /// For MVC controllers: ModelState is passed to the view automatically.
    /// </summary>
    public class ValidateModelStateAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            bool handledByAction = context.ActionDescriptor.EndpointMetadata
                .OfType<ManualModelStateValidationAttribute>()
                .Any();

            if (!handledByAction && !context.ModelState.IsValid)
            {
                // Return BadRequest with validation errors
                // This works for both API and MVC controllers
                context.Result = new BadRequestObjectResult(context.ModelState);
            }
        }
    }
}
