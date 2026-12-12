using System;
using System.Globalization;
using SailScores.Core.Model;
using SailScores.Web.Services;
using Xunit;

namespace SailScores.Test.Unit.Web.Services
{
    public class RegattaTabMarkerTests
    {
        private static readonly DateTime Today = new(2026, 5, 10);
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

        private static Regatta Regatta(DateTime? start, DateTime? end = null) =>
            new() { StartDate = start, EndDate = end };

        [Fact]
        public void For_RegattaUnderway_ReturnsNow()
        {
            var result = RegattaTabMarker.For(
                new[] { Regatta(Today.AddDays(-1), Today.AddDays(1)) }, Today, English);

            Assert.Equal("Now", result);
        }

        [Fact]
        public void For_OneDayRegattaToday_ReturnsNow()
        {
            var result = RegattaTabMarker.For(new[] { Regatta(Today) }, Today.AddHours(15), English);

            Assert.Equal("Now", result);
        }

        [Fact]
        public void For_UpcomingRegattas_ReturnsSoonestStart()
        {
            var result = RegattaTabMarker.For(
                new[] { Regatta(Today.AddDays(20)), Regatta(Today.AddDays(4)), Regatta(Today.AddDays(-30)) },
                Today, English);

            Assert.Equal("Next: May 14", result);
        }

        [Fact]
        public void For_NextRegattaTooFarOff_ReturnsNull()
        {
            var result = RegattaTabMarker.For(
                new[] { Regatta(Today.AddDays(RegattaTabMarker.UpcomingDays + 1)) }, Today, English);

            Assert.Null(result);
        }

        [Fact]
        public void For_OnlyPastOrUndatedRegattas_ReturnsNull()
        {
            var result = RegattaTabMarker.For(
                new[] { Regatta(Today.AddDays(-5), Today.AddDays(-3)), Regatta(null) }, Today, English);

            Assert.Null(result);
        }

        [Fact]
        public void For_NoRegattas_ReturnsNull()
        {
            Assert.Null(RegattaTabMarker.For(null, Today, English));
        }
    }
}
