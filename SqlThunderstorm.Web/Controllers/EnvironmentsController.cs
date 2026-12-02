using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class EnvironmentsController(
        ISqlThunderstormConfigurationStore configurationStore) : ControllerBase
    {
        private readonly SqlThunderstormConfiguration _configuration = configurationStore.Current;

        [HttpGet]
        public IActionResult GetEnvironments()
        {
            var groups = _configuration.Groups.Select(g => new
            {
                name = g.Name,
                environments = g.Environments.Select(e => new
                {
                    name = e.Name,
                    servers = e.Servers.Select(s => new
                    {
                        hostName = s.HostName,
                        port = s.Port,
                        databases = s.Databases.Select(d => d.Name).ToArray()
                    }).ToArray()
                }).ToArray()
            }).ToArray();

            return Ok(groups);
        }
    }
}
