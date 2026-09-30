using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/global-settings")]
    public class GlobalSettingsController : AdmisionSettingsController
    {
        public GlobalSettingsController(IMediator mediator) : base(mediator)
        {
        }
    }
}
