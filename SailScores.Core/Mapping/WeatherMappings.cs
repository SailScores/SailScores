using System;
using System.Linq;
using SailScores.Api.Dtos;
using SailScores.Core.Model.OpenWeatherMap;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class WeatherMappings
{
    public static Model.Weather ToModel(this Db.Weather source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Weather
        {
            Id = source.Id,
            Description = source.Description,
            Icon = source.Icon,
            TemperatureString = source.TemperatureString,
            TemperatureDegreesKelvin = source.TemperatureDegreesKelvin,
            WindSpeedString = source.WindSpeedString,
            WindSpeedMeterPerSecond = source.WindSpeedMeterPerSecond,
            WindDirectionString = source.WindDirectionString,
            WindDirectionDegrees = source.WindDirectionDegrees,
            WindGustString = source.WindGustString,
            WindGustMeterPerSecond = source.WindGustMeterPerSecond,
            Humidity = source.Humidity,
            CloudCoverPercent = source.CloudCoverPercent,
            CreatedDate = source.CreatedDate
        };
    }

    public static Db.Weather ToDb(this Model.Weather source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Weather
        {
            Id = source.Id,
            Description = source.Description,
            Icon = source.Icon,
            TemperatureString = source.TemperatureString,
            TemperatureDegreesKelvin = source.TemperatureDegreesKelvin,
            WindSpeedString = source.WindSpeedString,
            WindSpeedMeterPerSecond = source.WindSpeedMeterPerSecond,
            WindDirectionString = source.WindDirectionString,
            WindDirectionDegrees = source.WindDirectionDegrees,
            WindGustString = source.WindGustString,
            WindGustMeterPerSecond = source.WindGustMeterPerSecond,
            Humidity = source.Humidity,
            CloudCoverPercent = source.CloudCoverPercent,
            CreatedDate = source.CreatedDate
        };
    }

    /// <summary>A new entity; Id and CreatedDate are left for the caller.</summary>
    public static Db.Weather ToDb(this WeatherDto source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new Db.Weather();
        source.CopyTo(target);
        return target;
    }

    /// <summary>Copies the weather values; Id and CreatedDate are left as they are.</summary>
    public static void CopyTo(this WeatherDto source, Db.Weather target)
    {
        if (source == null)
        {
            return;
        }

        target.Description = source.Description;
        target.Icon = source.Icon;
        target.TemperatureString = source.TemperatureString;
        target.TemperatureDegreesKelvin = source.TemperatureDegreesKelvin;
        target.WindSpeedString = source.WindSpeedString;
        target.WindSpeedMeterPerSecond = source.WindSpeedMeterPerSecond;
        target.WindDirectionString = source.WindDirectionString;
        target.WindDirectionDegrees = source.WindDirectionDegrees;
        target.WindGustString = source.WindGustString;
        target.WindGustMeterPerSecond = source.WindGustMeterPerSecond;
        target.Humidity = source.Humidity;
        target.CloudCoverPercent = source.CloudCoverPercent;
    }

    /// <summary>
    /// Weather from an OpenWeatherMap response. The display strings are left empty;
    /// CreatedDate is now.
    /// </summary>
    public static Model.Weather ToModel(this CurrentWeatherResponse source)
    {
        if (source == null)
        {
            return null;
        }

        var conditions = source.Weather?.ToList();
        return new Model.Weather
        {
            Description = conditions == null
                ? null
                : string.Join(", ", conditions.Select(w => w.Main)) + "; " +
                  string.Join(", ", conditions.Select(w => w.Description)),
            Icon = conditions?.FirstOrDefault()?.Icon,
            TemperatureDegreesKelvin = source.Main?.TemperatureDegreesKelvin,
            WindSpeedMeterPerSecond = source.Wind?.Speed,
            WindDirectionDegrees = source.Wind?.Degrees,
            WindGustMeterPerSecond = source.Wind?.Gust,
            Humidity = source.Main?.HumidityPercent,
            CloudCoverPercent = source.Clouds?.CoverPercent,
            CreatedDate = DateTime.Now
        };
    }

    public static WeatherDto ToDto(this Model.Weather source)
    {
        if (source == null)
        {
            return null;
        }

        return new WeatherDto
        {
            Description = source.Description,
            Icon = source.Icon,
            TemperatureString = source.TemperatureString,
            TemperatureDegreesKelvin = source.TemperatureDegreesKelvin,
            WindSpeedString = source.WindSpeedString,
            WindSpeedMeterPerSecond = source.WindSpeedMeterPerSecond,
            WindDirectionString = source.WindDirectionString,
            WindDirectionDegrees = source.WindDirectionDegrees,
            WindGustString = source.WindGustString,
            WindGustMeterPerSecond = source.WindGustMeterPerSecond,
            Humidity = source.Humidity,
            CloudCoverPercent = source.CloudCoverPercent
        };
    }
}
