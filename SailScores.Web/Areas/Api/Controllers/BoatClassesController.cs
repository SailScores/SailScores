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
    public class BoatClassesController : ControllerBase
    {
        private readonly CoreServices.IClubService _clubService;
        private readonly CoreServices.IBoatClassService _classService;
        private readonly IAuthorizationService _authService;

        public BoatClassesController(
            CoreServices.IClubService clubService,
            CoreServices.IBoatClassService classService,
            IAuthorizationService authService)
        {
            _clubService = clubService;
            _classService = classService;
            _authService = authService;
        }

        [HttpGet]
        public async Task<IEnumerable<BoatClassDto>> Get(Guid clubId)
        {
            var club = await _clubService.GetFullClubExceptScores(clubId);
            return club.BoatClasses.MapList(x => x.ToDto());
        }

        [HttpPost]
        public async Task<ActionResult<Guid>> Post([FromBody] BoatClassDto boatClass)
        {
            // As on the site.
            if (!await _authService.IsUserClubAdministrator(User, boatClass.ClubId))
            {
                return Unauthorized();
            }
            var classBizObj = boatClass.ToModel();
            await _classService.SaveNew(classBizObj);
            var savedClass =
                (await _clubService.GetFullClubExceptScores(boatClass.ClubId))
                .BoatClasses
                .First(c => c.Name == boatClass.Name);
            return Ok(savedClass.Id);
        }
    }
}
