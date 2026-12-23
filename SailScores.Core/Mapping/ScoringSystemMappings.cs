using System.Collections.Generic;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

/// <summary>
/// <c>ToModel()</c> leaves ParentSystem null. <c>ToModelGraph()</c> also converts the
/// loaded parent systems (see <see cref="GraphMappingContext"/>). Settings and the
/// inherited and effective values are filled by ScoringService, not here.
/// </summary>
public static class ScoringSystemMappings
{
    /// <summary>Own fields, ScoreCodes and ScoreCodeGroups; ParentSystem is left null.</summary>
    public static Model.ScoringSystem ToModel(this Db.ScoringSystem source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.ScoringSystem
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            DiscardPattern = source.DiscardPattern,
            ScoreCodes = source.ScoreCodes.MapList(c => c.ToModel()),
            ParentSystemId = source.ParentSystemId,
            ScoreCodeGroups = source.ScoreCodeGroups.MapList(g => g.ToModel()),
            ParticipationPercent = source.ParticipationPercent,
            CalculatorType = source.CalculatorType,
            DiscardMethod = source.DiscardMethod
        };
    }

    /// <summary>Converts the whole loaded graph; see <see cref="GraphMappingContext"/>.</summary>
    public static Model.ScoringSystem ToModelGraph(this Db.ScoringSystem source)
        => source.ToModelGraph(new GraphMappingContext());

    /// <summary>One graph for the whole list: shared objects stay shared.</summary>
    public static List<Model.ScoringSystem> ToModelGraph(this IEnumerable<Db.ScoringSystem> source)
    {
        var context = new GraphMappingContext();
        return source.MapList(s => s.ToModelGraph(context));
    }

    internal static Model.ScoringSystem ToModelGraph(this Db.ScoringSystem source, GraphMappingContext context)
    {
        if (source == null)
        {
            return null;
        }
        if (context.TryGet(source, out Model.ScoringSystem done))
        {
            return done;
        }

        var result = source.ToModel();
        context.Add(source, result);
        result.ParentSystem = source.ParentSystem.ToModelGraph(context);
        return result;
    }

    /// <summary>
    /// Own fields and ParentSystemId. ParentSystem, ScoreCodes and ScoreCodeGroups are
    /// not converted; Settings and CalculatorType are saved by ScoringService.
    /// </summary>
    public static Db.ScoringSystem ToDb(this Model.ScoringSystem source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.ScoringSystem
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ParentSystemId = source.ParentSystemId,
            Name = source.Name,
            DiscardPattern = source.DiscardPattern,
            ParticipationPercent = source.ParticipationPercent,
            DiscardMethod = source.DiscardMethod
        };
    }

    public static Model.ScoreCodeGroup ToModel(this Db.ScoreCodeGroup source)
        => source == null ? null : new Model.ScoreCodeGroup(source);

    public static Db.ScoreCodeGroup ToDb(this Model.ScoreCodeGroup source)
        => source?.ToDbObject();

    /// <summary>
    /// Copies every property onto another ScoringSystem, such as a view model that inherits
    /// from it. Lists are new lists of the same objects (a missing list becomes empty);
    /// ParentSystem and the settings are the same objects.
    /// </summary>
    public static void CopyTo(this Model.ScoringSystem source, Model.ScoringSystem target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.Name = source.Name;
        target.DiscardPattern = source.DiscardPattern;
        target.EffectiveDiscardPattern = source.EffectiveDiscardPattern;
        target.ScoreCodes = source.ScoreCodes.MapList(x => x);
        target.ParentSystemId = source.ParentSystemId;
        target.ParentSystem = source.ParentSystem;
        target.InheritedScoreCodes = source.InheritedScoreCodes.MapList(x => x);
        target.ScoreCodeGroups = source.ScoreCodeGroups.MapList(x => x);
        target.InheritedScoreCodeGroups = source.InheritedScoreCodeGroups.MapList(x => x);
        target.ParticipationPercent = source.ParticipationPercent;
        target.EffectiveParticipationPercent = source.EffectiveParticipationPercent;
        target.CalculatorType = source.CalculatorType;
        target.Settings = source.Settings;
        target.EffectiveSettings = source.EffectiveSettings;
        target.DiscardMethod = source.DiscardMethod;
        target.EffectiveDiscardMethod = source.EffectiveDiscardMethod;
    }
}
