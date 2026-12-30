using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Api.Dtos;
using SailScores.Web.Models.SailScores;
using SailScores.Core.Mapping;
using SailScores.Identity.Entities;
using SailScores.Web.Extensions;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Areas.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public class RacesController : ControllerBase
    {
        private readonly Core.Services.IRaceService _service;
        private readonly IAuthorizationService _authService;
        private readonly UserManager<ApplicationUser> _userManager;

        public RacesController(
            Core.Services.IRaceService service,
            IAuthorizationService authService,
            UserManager<ApplicationUser> userManager)
        {
            _service = service;
            _authService = authService;
            _userManager = userManager;
        }

        [HttpGet]
        public async Task<IEnumerable<RaceDto>> Get(Guid clubId)
        {
            var races = await _service.GetRacesAsync(clubId);
            return races.MapList(x => x.ToDto());
        }

        [HttpGet("{identifier}")]
        public async Task<RaceDto> Get([FromRoute] String identifier)
        {
            var r = await _service.GetRaceAsync(Guid.Parse(identifier));

            return r.ToDto();
        }

        [HttpPost]
        public async Task<ActionResult<Guid>> Post([FromBody] RaceDto race)
        {
            if (!await _authService.CanUserEdit(User, race.ClubId))
            {
                return Unauthorized();
            }
            race.UpdatedBy = await GetUserNameAsync();
            try
            {
                return Ok(await _service.SaveAsync(race));
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized();
            }
        }


        [AllowAnonymous]
        [HttpGet("racenumber")]
        public async Task<RaceNumberViewModel> GetRaceNumber(
            Guid clubId,
            Guid fleetId,
            DateTime raceDate,
            Guid? regattaId = null)
        {
            int raceNumber = await _service.GetNewRaceNumberAsync(
                clubId,
                fleetId,
                raceDate,
                regattaId);

            return new RaceNumberViewModel
            {
                Order = raceNumber,
                Date = raceDate,
                Fleet = fleetId
            };
        }

        private Task<string> GetUserNameAsync()
            => _userManager.GetDisplayNameAsync(User, _authService.GetUserEmailOrName(User));
    }
}
