using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class SystemAlertMappings
{
    public static Model.SystemAlert ToModel(this Db.SystemAlert source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.SystemAlert
        {
            Id = source.Id,
            Content = source.Content,
            ExpiresUtc = source.ExpiresUtc,
            CreatedDate = source.CreatedDate,
            CreatedBy = source.CreatedBy,
            IsDeleted = source.IsDeleted
        };
    }
}
