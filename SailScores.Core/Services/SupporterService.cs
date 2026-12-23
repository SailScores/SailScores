using Microsoft.EntityFrameworkCore;
using SailScores.Core.Model;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SailScores.Core.Mapping;

namespace SailScores.Core.Services
{
    public class SupporterService : ISupporterService
    {
        private readonly ISailScoresContext _dbContext;

        public SupporterService(
            ISailScoresContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<IEnumerable<Supporter>> GetVisibleSupportersAsync()
        {
            var now = DateTime.UtcNow;
            var dbSupporters = await _dbContext.Supporters
                .Where(s => s.IsVisible && (!s.ExpirationDate.HasValue || s.ExpirationDate > now))
                .OrderBy(s => s.Name)
                .ToListAsync();

            return dbSupporters.MapList(s => s.ToModel());
        }

        public async Task<IEnumerable<Supporter>> GetAllSupportersAsync()
        {
            var dbSupporters = await _dbContext.Supporters
                .OrderBy(s => s.Name)
                .ToListAsync();

            return dbSupporters.MapList(s => s.ToModel());
        }

        public async Task<Supporter> GetSupporterAsync(Guid id)
        {
            var dbSupporter = await _dbContext.Supporters
                .FirstOrDefaultAsync(s => s.Id == id);

            return dbSupporter.ToModel();
        }

        public async Task SaveNewSupporter(Supporter supporter)
        {
            var dbSupporter = supporter.ToDb();
            dbSupporter.Id = Guid.NewGuid();

            await _dbContext.Supporters.AddAsync(dbSupporter);
            await _dbContext.SaveChangesAsync();
        }

        public async Task UpdateSupporter(Supporter supporter)
        {
            var dbSupporter = await _dbContext.Supporters
                .FirstOrDefaultAsync(s => s.Id == supporter.Id);

            if (dbSupporter != null)
            {
                supporter.CopyTo(dbSupporter);
                await _dbContext.SaveChangesAsync();
            }
        }

        public async Task DeleteSupporter(Guid id)
        {
            var dbSupporter = await _dbContext.Supporters
                .FirstOrDefaultAsync(s => s.Id == id);

            if (dbSupporter != null)
            {
                dbSupporter.IsVisible = false;
                await _dbContext.SaveChangesAsync();
            }
        }
    }
}
