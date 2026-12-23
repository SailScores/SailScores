using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

/// <summary>Custom competitor fields: their definitions and each competitor's values.</summary>
public static class CompetitorFieldMappings
{
    public static Model.CompetitorFieldDefinition ToModel(this Db.CompetitorFieldDefinition source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.CompetitorFieldDefinition
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            DisplayHeader = source.DisplayHeader,
            DataType = (Model.CustomFieldDataType)source.DataType,
            DisplayOrder = source.DisplayOrder,
            IsActive = source.IsActive,
            HighlyVisible = source.HighlyVisible ?? false
        };
    }

    public static Db.CompetitorFieldDefinition ToDb(this Model.CompetitorFieldDefinition source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new Db.CompetitorFieldDefinition();
        source.CopyTo(target);
        return target;
    }

    /// <summary>Copies every value, Id included. Club, Values and TemplateFields are left as they are.</summary>
    public static void CopyTo(this Model.CompetitorFieldDefinition source, Db.CompetitorFieldDefinition target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.Name = source.Name;
        target.DisplayHeader = source.DisplayHeader;
        target.DataType = (Db.CustomFieldDataType)source.DataType;
        target.DisplayOrder = source.DisplayOrder;
        target.IsActive = source.IsActive;
        target.HighlyVisible = source.HighlyVisible;
    }

    public static Model.CompetitorFieldValue ToModel(this Db.CompetitorFieldValue source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.CompetitorFieldValue
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            FieldDefinitionId = source.FieldDefinitionId,
            Value = source.Value,
            EffectiveFrom = source.EffectiveFrom,
            EffectiveTo = source.EffectiveTo,
            Notes = source.Notes
        };
    }

    public static Db.CompetitorFieldValue ToDb(this Model.CompetitorFieldValue source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new Db.CompetitorFieldValue();
        source.CopyTo(target);
        return target;
    }

    /// <summary>Copies every value, Id included. Competitor and FieldDefinition are left as they are.</summary>
    public static void CopyTo(this Model.CompetitorFieldValue source, Db.CompetitorFieldValue target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.CompetitorId = source.CompetitorId;
        target.FieldDefinitionId = source.FieldDefinitionId;
        target.Value = source.Value;
        target.EffectiveFrom = source.EffectiveFrom;
        target.EffectiveTo = source.EffectiveTo;
        target.Notes = source.Notes;
    }
}
