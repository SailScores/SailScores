using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SailScores.Core.Model;
using SailScores.Web.Services;
using Xunit;
using ConversionService = SailScores.Core.Services.ConversionService;
using IClubService = SailScores.Core.Services.IClubService;
using CoreWeatherService = SailScores.Core.Services.IWeatherService;

namespace SailScores.Test.Unit.Web.Services;

public class WeatherServiceTests
{
    private readonly Mock<IClubService> _clubService = new();
    private readonly WeatherService _service;
    private readonly Guid _clubId = Guid.NewGuid();

    public WeatherServiceTests()
    {
        _service = new WeatherService(
            _clubService.Object,
            Mock.Of<CoreWeatherService>(),
            new ConversionService(NullLogger<ConversionService>.Instance));
    }

    [Theory]
    [InlineData(false, null, null)]
    [InlineData(true, null, null)]
    [InlineData(true, " \t", " ")]
    public async Task ConvertToLocalizedWeather_MissingUnits_UsesFahrenheitAndKnots(
        bool hasSettings, string temperatureUnits, string windSpeedUnits)
    {
        _clubService.Setup(s => s.GetMinimalClub(_clubId)).ReturnsAsync(new Club
        {
            WeatherSettings = hasSettings
                ? new WeatherSettings { TemperatureUnits = temperatureUnits, WindSpeedUnits = windSpeedUnits }
                : null
        });
        var weather = new Weather
        {
            TemperatureDegreesKelvin = 293.15m,
            WindSpeedMeterPerSecond = 10m,
            WindGustMeterPerSecond = 15m
        };

        var result = await _service.ConvertToLocalizedWeather(weather, _clubId);

        Assert.Equal("Fahrenheit", result.TemperatureUnits);
        Assert.Equal("knots", result.WindSpeedUnits);
        Assert.Equal("68", result.Temperature);
        Assert.Equal("19", result.WindSpeed);
        Assert.Equal("29", result.WindGust);
    }

    [Fact]
    public async Task ConvertToLocalizedWeather_ConfiguredUnits_UsesConfiguredUnits()
    {
        _clubService.Setup(s => s.GetMinimalClub(_clubId)).ReturnsAsync(new Club
        {
            WeatherSettings = new WeatherSettings { TemperatureUnits = "Fahrenheit", WindSpeedUnits = "MPH" }
        });
        var weather = new Weather
        {
            TemperatureDegreesKelvin = 273.15m,
            WindSpeedMeterPerSecond = 10m,
            WindGustMeterPerSecond = 15m
        };

        var result = await _service.ConvertToLocalizedWeather(weather, _clubId);

        Assert.Equal("Fahrenheit", result.TemperatureUnits);
        Assert.Equal("MPH", result.WindSpeedUnits);
        Assert.Equal("32", result.Temperature);
        Assert.Equal("22", result.WindSpeed);
        Assert.Equal("34", result.WindGust);
    }

    [Theory]
    [InlineData("Fahrenheit", null, "Fahrenheit", "knots", "32", "19")]
    [InlineData(null, "MPH", "Fahrenheit", "MPH", "32", "22")]
    public async Task ConvertToLocalizedWeather_OneMissingUnit_DefaultsOnlyThatUnit(
        string temperatureUnits, string windUnits, string expectedTemperatureUnits, string expectedWindUnits,
        string expectedTemperature, string expectedWind)
    {
        _clubService.Setup(s => s.GetMinimalClub(_clubId)).ReturnsAsync(new Club
        {
            WeatherSettings = new WeatherSettings { TemperatureUnits = temperatureUnits, WindSpeedUnits = windUnits }
        });
        var weather = new Weather { TemperatureDegreesKelvin = 273.15m, WindSpeedMeterPerSecond = 10m };

        var result = await _service.ConvertToLocalizedWeather(weather, _clubId);

        Assert.Equal(expectedTemperatureUnits, result.TemperatureUnits);
        Assert.Equal(expectedWindUnits, result.WindSpeedUnits);
        Assert.Equal(expectedTemperature, result.Temperature);
        Assert.Equal(expectedWind, result.WindSpeed);
    }

    [Fact]
    public async Task ConvertToLocalizedWeather_NoNumericWeather_PreservesText()
    {
        _clubService.Setup(s => s.GetMinimalClub(_clubId)).ReturnsAsync(new Club());
        var weather = new Weather
        {
            TemperatureString = "warm",
            WindSpeedString = "light",
            WindGustString = "variable"
        };

        var result = await _service.ConvertToLocalizedWeather(weather, _clubId);

        Assert.Equal("warm", result.Temperature);
        Assert.Equal("light", result.WindSpeed);
        Assert.Equal("variable", result.WindGust);
    }
}
