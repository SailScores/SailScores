using System;
using System.Collections.Generic;
using SailScores.Core.Model.Summary;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

public static class ClubSummaryMappings
{
    /// <summary>
    /// A summary has no fleets, competitors or other linked lists, so those come out empty and
    /// DefaultScoringSystemId is empty.
    /// </summary>
    public static Dto.ClubDto ToDto(this ClubSummary source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.ClubDto
        {
            Id = source.Id,
            Name = source.Name,
            Initials = source.Initials,
            Description = source.Description,
            IsHidden = source.IsHidden,
            FleetIds = new List<Guid>(),
            CompetitorIds = new List<Guid>(),
            BoatClassIds = new List<Guid>(),
            SeasonIds = new List<Guid>(),
            SeriesIds = new List<Guid>(),
            RaceIds = new List<Guid>(),
            ScoringSystemIds = new List<Guid>()
        };
    }
}
