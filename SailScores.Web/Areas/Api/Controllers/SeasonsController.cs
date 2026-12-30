using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SailScores.Api.Dtos;
using SailScores.Core.Model;
using SailScores.Core.Mapping;
using IAuthorizationService = SailScores.Web.Services.Interfaces.IAuthorizationService;

namespace SailScores.Web.Areas.Api.Controllers
{
    [Route("api/[controller]")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    [ApiController]
    public class SeasonsController : ControllerBase
    {
        private readonly Core.Services.IClubService _clubService;
        private readonly IAuthorizationService _authService;

        public SeasonsController(
            Core.Services.IClubService clubService,
            IAuthorizationService authService)
        {
            _clubService = clubService;
            _authService = authService;
        }

        [HttpGet]
        public async Task<IEnumerable<SeasonDto>> Get(Guid clubId)
        {
            var club = await _clubService.GetFullClubExceptScores(clubId);
            return club.Seasons.MapList(x => x.ToDto());
        }

        [HttpPost]
        public async Task<ActionResult<Guid>> Post([FromBody] SeasonDto season)
        {
            // As on the site.
            if (!await _authService.IsUserClubAdministrator(User, season.ClubId))
            {
                return Unauthorized();
            }
            var seasonBizObj = season.ToModel();
            await _clubService.SaveNewSeason(seasonBizObj);
            var savedSeason =
                (await _clubService.GetFullClubExceptScores(season.ClubId))
                .Seasons
                .First(c => c.Name == season.Name);
            return Ok(savedSeason.Id);
        }

    }
}
