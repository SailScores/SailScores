-- Read-only diagnostic: clubs with missing weather settings or blank unit values.
-- Match the whitespace characters recognized by .NET's String.IsNullOrWhiteSpace.
DECLARE @Whitespace nvarchar(25) =
    NCHAR(9) + NCHAR(10) + NCHAR(11) + NCHAR(12) + NCHAR(13) + NCHAR(32) + NCHAR(133)
    + NCHAR(160) + NCHAR(5760) + NCHAR(8192) + NCHAR(8193) + NCHAR(8194) + NCHAR(8195)
    + NCHAR(8196) + NCHAR(8197) + NCHAR(8198) + NCHAR(8199) + NCHAR(8200) + NCHAR(8201)
    + NCHAR(8202) + NCHAR(8232) + NCHAR(8233) + NCHAR(8239) + NCHAR(8287) + NCHAR(12288);

SELECT
    c.Id AS ClubId,
    c.Initials,
    c.Name,
    c.WeatherSettingsId,
    ws.TemperatureUnits,
    ws.WindSpeedUnits
FROM Clubs AS c
LEFT JOIN WeatherSettings AS ws ON ws.Id = c.WeatherSettingsId
WHERE NULLIF(LTRIM(RTRIM(TRANSLATE(ws.TemperatureUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL
   OR NULLIF(LTRIM(RTRIM(TRANSLATE(ws.WindSpeedUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL
ORDER BY c.Name, c.Initials;

-- Fix section: set @ApplyFix to 1 to create missing settings and fill blank units.
-- Existing nonblank unit choices are preserved. Temperature defaults to Fahrenheit; wind defaults to knots.
DECLARE @ApplyFix bit = 0;

IF @ApplyFix = 1
BEGIN
    BEGIN TRANSACTION;

    DECLARE @NewWeatherSettings TABLE
    (
        ClubId uniqueidentifier NOT NULL,
        WeatherSettingsId uniqueidentifier NOT NULL
    );

    INSERT INTO @NewWeatherSettings (ClubId, WeatherSettingsId)
    SELECT c.Id, NEWID()
    FROM Clubs AS c
    WHERE c.WeatherSettingsId IS NULL;

    INSERT INTO WeatherSettings (Id, TemperatureUnits, WindSpeedUnits)
    SELECT WeatherSettingsId, N'Fahrenheit', N'knots'
    FROM @NewWeatherSettings;

    UPDATE c
    SET WeatherSettingsId = n.WeatherSettingsId
    FROM Clubs AS c
    INNER JOIN @NewWeatherSettings AS n ON n.ClubId = c.Id;

    UPDATE ws
    SET TemperatureUnits = CASE
            WHEN NULLIF(LTRIM(RTRIM(TRANSLATE(ws.TemperatureUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL
                THEN N'Fahrenheit'
            ELSE ws.TemperatureUnits
        END,
        WindSpeedUnits = CASE
            WHEN NULLIF(LTRIM(RTRIM(TRANSLATE(ws.WindSpeedUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL
                THEN N'knots'
            ELSE ws.WindSpeedUnits
        END
    FROM WeatherSettings AS ws
    INNER JOIN Clubs AS c ON c.WeatherSettingsId = ws.Id
    WHERE NULLIF(LTRIM(RTRIM(TRANSLATE(ws.TemperatureUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL
       OR NULLIF(LTRIM(RTRIM(TRANSLATE(ws.WindSpeedUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL;

    COMMIT TRANSACTION;

    SELECT
        c.Id AS ClubId,
        c.Initials,
        c.Name,
        c.WeatherSettingsId,
        ws.TemperatureUnits,
        ws.WindSpeedUnits
    FROM Clubs AS c
    LEFT JOIN WeatherSettings AS ws ON ws.Id = c.WeatherSettingsId
    WHERE NULLIF(LTRIM(RTRIM(TRANSLATE(ws.TemperatureUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL
       OR NULLIF(LTRIM(RTRIM(TRANSLATE(ws.WindSpeedUnits, @Whitespace, REPLICATE(N' ', 25)))), N'') IS NULL
    ORDER BY c.Name, c.Initials;
END;
