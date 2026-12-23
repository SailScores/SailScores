using SailScores.Api.Dtos;
using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class RaceMappings
{
    /// <summary>
    /// Scores become score view models; Fleet, Season and the series are the same objects.
    /// Regatta and Weather are left for the caller.
    /// </summary>
    public static RaceViewModel ToViewModel(this Model.Race source)
    {
        if (source == null)
        {
            return null;
        }

        return new RaceViewModel
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Date = source.Date,
            Order = source.Order,
            Description = source.Description,
            TrackingUrl = source.TrackingUrl,
            Fleet = source.Fleet,
            Series = source.Series.MapList(x => x),
            Season = source.Season,
            State = source.State,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            CourseDistance = source.CourseDistance,
            PhrfTotB = source.PhrfTotB,
            StartTime = source.StartTime,
            TrackTimes = source.TrackTimes,
            RaceSetId = source.RaceSetId,
            StartName = source.StartName,
            StartRank = source.StartRank,
            Scores = source.Scores.MapList(x => x.ToViewModel())
        };
    }

    /// <summary>
    /// The race for its edit form: FleetId, SeriesIds and RegattaId come from Fleet, Series
    /// and Regatta. The form's own Regatta (a summary) and the option lists are left for
    /// the caller, and so is the hidden RaceViewModel.Regatta.
    /// </summary>
    public static RaceWithOptionsViewModel ToWithOptionsViewModel(this RaceViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new RaceWithOptionsViewModel();
        source.CopyTo(target);
        ((RaceViewModel)target).Regatta = null;
        target.FleetId = source.Fleet?.Id ?? Guid.Empty;
        target.SeriesIds = source.Series.MapList(x => x.Id);
        target.RegattaId = source.Regatta?.Id;
        return target;
    }

    /// <summary>
    /// The race as the form has it. Scores become Core scores (code points read from the
    /// text box); Fleet, Season and the series are the same objects. Weather is left for
    /// the caller.
    /// </summary>
    public static Model.Race ToModel(this RaceWithOptionsViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Race
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Date = source.Date,
            Order = source.Order,
            Description = source.Description,
            TrackingUrl = source.TrackingUrl,
            Fleet = source.Fleet,
            Scores = source.Scores.MapList(x => x.ToModel()),
            Series = source.Series.MapList(x => x),
            Season = source.Season,
            State = source.State,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            CourseDistance = source.CourseDistance,
            PhrfTotB = source.PhrfTotB,
            StartTime = source.StartTime,
            TrackTimes = source.TrackTimes,
            RaceSetId = source.RaceSetId,
            StartName = source.StartName,
            StartRank = source.StartRank
        };
    }

    /// <summary>
    /// The race for saving. FleetId comes from Fleet and RegattaId from the RaceViewModel
    /// regatta, as AutoMapper did: for the race form's view model the caller fills them in
    /// itself. Weather is left for the caller.
    /// </summary>
    public static RaceDto ToDto(this RaceViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new RaceDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Date = source.Date,
            Order = source.Order,
            Description = source.Description,
            TrackingUrl = source.TrackingUrl,
            FleetId = source.Fleet?.Id ?? Guid.Empty,
            RegattaId = source.Regatta?.Id,
            ScoreIds = source.Scores.MapList(x => x.Id),
            Scores = source.Scores.MapList(x => x.ToDto()),
            SeriesIds = source.Series.MapList(x => x.Id),
            State = source.State ?? default,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy,
            StartTime = source.StartTime,
            TrackTimes = source.TrackTimes,
            CourseDistance = source.CourseDistance,
            PhrfTotB = source.PhrfTotB
        };
    }

    /// <summary>
    /// The race for lists: fleet names and series links are flattened; scores become score
    /// view models. Weather is left for the caller.
    /// </summary>
    public static RaceSummaryViewModel ToSummaryViewModel(this Model.Race source)
    {
        if (source == null)
        {
            return null;
        }

        return new RaceSummaryViewModel
        {
            Id = source.Id,
            Name = source.Name,
            Date = source.Date,
            Order = source.Order,
            Description = source.Description,
            FleetName = source.Fleet?.Name,
            FleetShortName = source.Fleet?.ShortName,
            SeriesUrlAndNames = source.Series.MapList(x => new KeyValuePair<string, string>(x.UrlName, x.Name)),
            Season = source.Season,
            Scores = source.Scores.MapList(x => x.ToViewModel()),
            State = source.State,
            UpdatedDate = source.UpdatedDate
        };
    }

    /// <summary>
    /// Copies every RaceViewModel property onto another, such as the race form's view model
    /// that inherits from it. Lists are new lists of the same objects (a missing list
    /// becomes empty); linked objects are the same objects.
    /// </summary>
    public static void CopyTo(this RaceViewModel source, RaceViewModel target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.Name = source.Name;
        target.Date = source.Date;
        target.Order = source.Order;
        target.Description = source.Description;
        target.TrackingUrl = source.TrackingUrl;
        target.Fleet = source.Fleet;
        target.Series = source.Series.MapList(x => x);
        target.Regatta = source.Regatta;
        target.Season = source.Season;
        target.State = source.State;
        target.Weather = source.Weather;
        target.UpdatedDate = source.UpdatedDate;
        target.UpdatedBy = source.UpdatedBy;
        target.CourseDistance = source.CourseDistance;
        target.PhrfTotB = source.PhrfTotB;
        target.StartTime = source.StartTime;
        target.TrackTimes = source.TrackTimes;
        target.ShowCorrectedTime = source.ShowCorrectedTime;
        target.RaceSetId = source.RaceSetId;
        target.StartName = source.StartName;
        target.StartRank = source.StartRank;
        target.CorrectedTimeNote = source.CorrectedTimeNote;
        target.ShownPhrfTotB = source.ShownPhrfTotB;
        target.Scores = source.Scores.MapList(x => x);
    }
}
