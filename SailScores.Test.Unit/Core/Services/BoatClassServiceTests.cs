using Microsoft.EntityFrameworkCore;
using SailScores.Core.Mapping;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Database;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Core.Services
{
    public class BoatClassServiceTests
    {
        private readonly BoatClass _fakeBoatClass;
        private readonly BoatClassService _service;
        private readonly ISailScoresContext _context;


        public BoatClassServiceTests()
        {


            var options = new DbContextOptionsBuilder<SailScoresContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            _context = new SailScoresContext(options);


            _fakeBoatClass = new BoatClass
            {
                Id = Guid.NewGuid(),
                Name = "Fake BoatClass"
            };

            _context.BoatClasses.Add(_fakeBoatClass.ToDb());
            _context.SaveChanges();

            _service = new SailScores.Core.Services.BoatClassService(_context);


        }

        [Fact]
        public async Task Update_CallsDb()
        {
            var changedClass = new BoatClass
            {
                Id = _fakeBoatClass.Id,
                Name = "New"
            };

            await _service.Update(changedClass);

            Assert.Equal("New", (await _context.BoatClasses.FirstAsync(TestContext.Current.CancellationToken)).Name);
        }

        [Fact]
        public async Task Delete_RemovesFromDb()
        {

            await _service.Delete(_fakeBoatClass.Id);

            Assert.Empty(_context.BoatClasses);
        }

        [Fact]
        public async Task SaveNew_AddsToDb()
        {
            var changedClass = new BoatClass
            {
                Id = Guid.NewGuid(),
                Name = "New"
            };

            await _service.SaveNew(changedClass);

            Assert.Equal(2, await _context.BoatClasses.CountAsync(TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task GetClass_ReturnsFromDb()
        {


            var result = await _service.GetClass(_fakeBoatClass.Id);

            Assert.Equal(_fakeBoatClass.Name, result.Name);
        }
    }
}
