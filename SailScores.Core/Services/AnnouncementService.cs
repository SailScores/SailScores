using Microsoft.EntityFrameworkCore;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Mapping;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Services
{
    public class AnnouncementService : IAnnouncementService
    {
        private readonly ISailScoresContext _dbContext;


        public AnnouncementService(
            ISailScoresContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task Delete(Guid announcementId)
        {
            var dbEntity = await _dbContext.Announcements.SingleAsync(a => a.Id == announcementId);
            dbEntity.IsDeleted = true;

            _dbContext.SaveChanges();
        }

        public async Task<Announcement> Get(Guid announcementId)
        {
            var dbEntity = await _dbContext.Announcements.SingleAsync(a => a.Id == announcementId);
            return dbEntity.ToModel();
        }

        public async Task SaveNew(Announcement announcement)
        {
            await _dbContext.EnsureRegattaInClubAsync(announcement.RegattaId, announcement.ClubId);
            var dbEntity = announcement.ToDb();
            _dbContext.Announcements.Add(dbEntity);
            await _dbContext.SaveChangesAsync();
        }

        public async Task Update(Announcement announcement)
        {
            var currentDbEntity = await _dbContext.Announcements.SingleAsync(a => a.Id == announcement.Id);
            OtherClubGuard.EnsureSameClub(currentDbEntity.ClubId, announcement.ClubId, "announcement");
            currentDbEntity.Content = announcement.Content;
            currentDbEntity.UpdatedLocalDate = announcement.UpdatedLocalDate;
            currentDbEntity.UpdatedBy = announcement.UpdatedBy;
            currentDbEntity.UpdatedDate = announcement.UpdatedDate;
            await _dbContext.SaveChangesAsync();

        }
    }
}
