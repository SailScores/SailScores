using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SailScores.Core.Model;
using SailScores.Api.Dtos;
using SailScores.Core.Mapping;
using SailScores.Identity.Entities;
using SailScores.Web.Extensions;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Areas.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public class CompetitorsController : ControllerBase
    {
        private readonly CoreServices.ICompetitorService _service;
        private readonly IAuthorizationService _authService;
        private readonly UserManager<ApplicationUser> _userManager;

        public CompetitorsController(
            CoreServices.ICompetitorService service,
            IAuthorizationService authService,
            UserManager<ApplicationUser> userManager)
        {
            _service = service;
            _authService = authService;
            _userManager = userManager;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IEnumerable<CompetitorDto>> Get(
            Guid clubId,
            Guid? fleetId,
            bool includeInactive = false)
        {
            var competitors = await _service.GetCompetitorsAsync(clubId, fleetId, includeInactive);
            return competitors.MapList(x => x.ToDto());
        }

        [HttpGet("{identifier}")]
        public async Task<CompetitorDto> Get([FromRoute] String identifier)
        {
            var c = await _service.GetCompetitorAsync(Guid.Parse(identifier));

            return c.ToDto();
        }

        // POST: api/competitors
        [HttpPost]
        public async Task<ActionResult<Guid>> Post([FromBody] CompetitorDto competitor)
        {
            if (!await _authService.CanUserEdit(User, competitor.ClubId))
            {
                return Unauthorized();
            }
            try
            {
                await _service.SaveAsync(competitor, await GetUserNameAsync());
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized();
            }

            var savedCompetitor =
                (await _service.GetCompetitorsAsync(competitor.ClubId, null, true))
                .First(c => c.Name == competitor.Name
                && c.SailNumber == competitor.SailNumber
                && c.AlternativeSailNumber == competitor.AlternativeSailNumber);
            return Ok(savedCompetitor.Id);
        }

        // PUT: api/competitors/5
        [HttpPut("{id}")]
        public async Task<ActionResult> Put(Guid id, [FromBody] CompetitorDto value)
        {
            if (!await _authService.CanUserEdit(User, value.ClubId))
            {
                return Unauthorized();
            }
            Competitor comp = value.ToModel();
            comp.Id = id;
            try
            {
                await _service.SaveAsync(comp, await GetUserNameAsync());
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized();
            }
            return Ok();
        }

        private Task<string> GetUserNameAsync()
            => _userManager.GetDisplayNameAsync(User, _authService.GetUserEmailOrName(User));
    }
}
