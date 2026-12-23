using System.Collections.Generic;
using SailScores.Test.Unit.Mapping.Coverage;
using Db = SailScores.Database.Entities;

namespace SailScores.Test.Unit.Mapping;

/// <summary>
/// A club's database objects linked both ways, as EF leaves them after fix-up:
/// fleets and competitors list each other, a series and its races list each other,
/// each score points back to its race, two races share a fleet, a season lists its
/// series, and scoring systems share a parent. Every other property is filled by
/// <see cref="FilledObjectFactory"/>. For graph mapping parity tests.
/// </summary>
public sealed class DbGraphFixture
{
    public Db.Club Club { get; }
    public Db.Fleet Fleet { get; }
    public Db.Fleet OtherFleet { get; }
    public List<Db.Competitor> Competitors { get; } = new();
    public Db.ScoringSystem ParentSystem { get; }
    public Db.ScoringSystem ClubSystem { get; }
    public Db.Season Season { get; }
    public Db.Series Series { get; }
    public Db.Series OtherSeries { get; }
    public List<Db.Race> Races { get; } = new();
    public Db.Regatta Regatta { get; }

    public DbGraphFixture()
    {
        var boatClass = Scalars<Db.BoatClass>();

        Fleet = NewFleet(boatClass);
        OtherFleet = NewFleet(boatClass);

        for (var i = 0; i < 3; i++)
        {
            var competitor = Scalars<Db.Competitor>();
            competitor.BoatClass = boatClass;
            competitor.BoatClassId = boatClass.Id;
            competitor.CompetitorFleets = new List<Db.CompetitorFleet>();
            competitor.ChangeHistory = new List<Db.CompetitorChange> { Scalars<Db.CompetitorChange>() };
            Competitors.Add(competitor);
            Join(competitor, Fleet);
            if (i == 0)
            {
                Join(competitor, OtherFleet);
            }
        }

        ParentSystem = NewSystem(null);
        ClubSystem = NewSystem(ParentSystem);
        var otherClubSystem = NewSystem(ParentSystem);

        Season = Scalars<Db.Season>();
        Season.DefaultScoringSystem = ClubSystem;
        Season.DefaultScoringSystemId = ClubSystem.Id;
        var seasonSeries = new List<Db.Series>();
        Season.Series = seasonSeries;

        Series = NewSeries(seasonSeries);
        Series.Fleet = Fleet;
        Series.FleetId = Fleet.Id;
        OtherSeries = NewSeries(seasonSeries);

        for (var i = 0; i < 3; i++)
        {
            var race = Scalars<Db.Race>();
            race.Fleet = Fleet;
            race.Weather = Scalars<Db.Weather>();
            race.Scores = new List<Db.Score>();
            race.SeriesRaces = new List<Db.SeriesRace>();
            foreach (var competitor in Competitors)
            {
                var score = Scalars<Db.Score>();
                score.Race = race;
                score.RaceId = race.Id;
                score.Competitor = competitor;
                score.CompetitorId = competitor.Id;
                race.Scores.Add(score);
            }
            Link(Series, race);
            if (i == 0)
            {
                Link(OtherSeries, race);
            }
            Races.Add(race);
        }

        Regatta = Scalars<Db.Regatta>();
        Regatta.Season = Season;
        Regatta.ScoringSystem = ClubSystem;
        Regatta.ScoringSystemId = ClubSystem.Id;
        Regatta.Announcements = new List<Db.Announcement> { Scalars<Db.Announcement>() };
        Regatta.RegattaSeries = new List<Db.RegattaSeries>
        {
            new() { Regatta = Regatta, RegattaId = Regatta.Id, Series = OtherSeries, SeriesId = OtherSeries.Id }
        };
        Regatta.RegattaFleet = new List<Db.RegattaFleet>
        {
            new() { Regatta = Regatta, RegattaId = Regatta.Id, Fleet = OtherFleet, FleetId = OtherFleet.Id }
        };

        Club = Scalars<Db.Club>();
        Club.WeatherSettings = Scalars<Db.WeatherSettings>();
        Club.BoatClasses = new List<Db.BoatClass> { boatClass };
        Club.Fleets = new List<Db.Fleet> { Fleet, OtherFleet };
        Club.Competitors = Competitors;
        Club.Seasons = new List<Db.Season> { Season };
        Club.Series = new List<Db.Series> { Series, OtherSeries };
        Club.Races = Races;
        Club.Regattas = new List<Db.Regatta> { Regatta };
        Club.DefaultScoringSystem = ClubSystem;
        Club.DefaultScoringSystemId = ClubSystem.Id;
        Club.ScoringSystems = new List<Db.ScoringSystem> { ClubSystem, otherClubSystem };
        Club.CompetitorFieldDefinitions = new List<Db.CompetitorFieldDefinition>
        {
            Scalars<Db.CompetitorFieldDefinition>()
        };
    }

    /// <summary>Every simple property filled; navigations and collections null.</summary>
    private static T Scalars<T>() => FilledObjectFactory.CreateWithNullCollections<T>(maxDepth: 0);

    private static Db.Fleet NewFleet(Db.BoatClass boatClass)
    {
        var fleet = Scalars<Db.Fleet>();
        fleet.CompetitorFleets = new List<Db.CompetitorFleet>();
        fleet.FleetBoatClasses = new List<Db.FleetBoatClass>
        {
            new() { Fleet = fleet, FleetId = fleet.Id, BoatClass = boatClass, BoatClassId = boatClass.Id }
        };
        return fleet;
    }

    private static void Join(Db.Competitor competitor, Db.Fleet fleet)
    {
        var link = new Db.CompetitorFleet
        {
            Competitor = competitor,
            CompetitorId = competitor.Id,
            Fleet = fleet,
            FleetId = fleet.Id
        };
        competitor.CompetitorFleets.Add(link);
        fleet.CompetitorFleets.Add(link);
    }

    private static Db.ScoringSystem NewSystem(Db.ScoringSystem parent)
    {
        var system = Scalars<Db.ScoringSystem>();
        system.ParentSystem = parent;
        system.ParentSystemId = parent?.Id;
        system.ScoreCodes = new List<Db.ScoreCode> { Scalars<Db.ScoreCode>() };
        system.ScoreCodeGroups = new List<Db.ScoreCodeGroup>();
        return system;
    }

    private Db.Series NewSeries(List<Db.Series> seasonSeries)
    {
        var series = Scalars<Db.Series>();
        series.Season = Season;
        series.ScoringSystem = ClubSystem;
        series.ScoringSystemId = ClubSystem.Id;
        series.RaceSeries = new List<Db.SeriesRace>();
        series.ChildLinks = new List<Db.SeriesToSeriesLink>();
        series.ParentLinks = new List<Db.SeriesToSeriesLink>();
        seasonSeries.Add(series);
        return series;
    }

    private static void Link(Db.Series series, Db.Race race)
    {
        var link = new Db.SeriesRace { Series = series, SeriesId = series.Id, Race = race, RaceId = race.Id };
        series.RaceSeries.Add(link);
        race.SeriesRaces.Add(link);
    }
}
