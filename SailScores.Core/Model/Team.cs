using System;
using System.Collections.Generic;

namespace SailScores.Core.Model
{
    // A team in one team racing event (a regatta), with its boats (competitors). A boat is on one
    // team in a regatta. See docs/Features-EventFormats-Teams.md.
    public class Team
    {
        public Guid Id { get; set; }
        public Guid ClubId { get; set; }
        public Guid RegattaId { get; set; }
        public String Name { get; set; }

        // A short form for grids and race cards ("RTYC"); null uses the name.
        public String ShortName { get; set; }

        // The team's position in the event's list: its seed or draw. 0 on a new team puts it last.
        public int Order { get; set; }

        public IList<Guid> MemberIds { get; set; } = new List<Guid>();

        public String DisplayShortName => String.IsNullOrWhiteSpace(ShortName) ? Name : ShortName;
    }

    // A team race's two teams and its flight. The teams are both null for a race without sides.
    public sealed record RaceSides(Guid? PortTeamId, Guid? StarboardTeamId, int? Flight);
}
