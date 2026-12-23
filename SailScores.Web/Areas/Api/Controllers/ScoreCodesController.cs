using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SailScores.Api.Dtos;
using SailScores.Core.Services;
using SailScores.Core.Mapping;

namespace SailScores.Web.Areas.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public class ScoreCodesController : ControllerBase
    {
        private readonly IScoringService _service;

        public ScoreCodesController(
            IScoringService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IEnumerable<ScoreCodeDto>> Get(Guid clubId)
        {
            var scoreCodes = await _service.GetScoreCodesAsync(clubId);
            return scoreCodes.MapList(x => x.ToDto());
        }

    }
}
