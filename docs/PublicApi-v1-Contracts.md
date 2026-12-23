# Public API v1 Contracts

This document defines response and error contracts for `/api/public/v1` endpoints.

## Cross-cutting Rules

- Routes are case-insensitive.
- Standard URL encoding applies to path and query values.
- URL-name route tokens use explicit names such as `seasonUrlName` and `seriesUrlName`.
- A GUID `Id` is always a valid replacement for a URL-name token in public routes.
- Date/time values are UTC and serialized as ISO 8601 round-trip (for example, `2026-01-15T18:42:13.511Z`).
- Known fields with no value return `null`.
- Optional include-only sections are omitted when not requested.
- Error responses use RFC 7807 `ProblemDetails` with `traceId` and `errorCode` extensions.

## Root Discovery

`GET /api/public/v1`

Response contract: `PublicApiRootResponseDto`

```json
{
  "version": "v1",
  "clubsIndexUrl": "/api/public/v1/clubs"
}
```

## Club Detail

`GET /api/public/v1/clubs/{clubToken}`

`clubToken` can be either `clubInitials` or a club `Guid`.

Response contract: `PublicClubDetailResponseDto`

```json
{
  "id": "8f7f9f76-7ee7-4eb0-bc88-2f7057b1d37a",
  "clubInitials": "MYC",
  "name": "My Club",
  "description": "Club Description",
  "url": "/api/public/v1/clubs/MYC",
  "htmlUrl": "/MYC",
  "updatedUtc": null
}
```

## List Responses

All list endpoints use `PublicListResponseDto<TItem>`.

### Paging

- Paging is optional.
- Query parameters:
  - `page` (1-based)
  - `pageSize`
- To enable paging, provide both `page` and `pageSize`.
- If paging parameters are omitted, endpoints return full lists.

### Fields

- `items` (array, required)
- `pagination` (object, optional)
  - included only when paging parameters are provided
  - fields: `page`, `pageSize`, `totalCount`
  - For example, with `page=2` and `pageSize=100`:  
```json
{
  "items": [...],
  "pagination": {
    "page": 2,
    "pageSize": 100,
    "totalCount": 257
  }
}
```

### Sorting Defaults

- Clubs list: alphabetical by `clubInitials`
- Competitor lists: A custom alphanumeric sort on `sailNumber` when present, then `CompetitorName`
- Other lists related to events: most recent first

### Item Contracts

- `PublicClubListItemDto`
- `PublicSeasonListItemDto`
- `PublicSeriesListItemDto`

## Series Detail

`GET /api/public/v1/clubs/{clubInitials}/seasons/{seasonUrlName}/series/{seriesUrlName}`

Response contract: `PublicSeriesDetailResponseDto`

### Core fields

- identity: `id`, `name`, `urlName`
- route identity: `clubInitials`, `seasonName`, `seasonUrlName`
- links/meta: `htmlUrl`, `updatedUtc`, `updatedBy`
- series metadata: `description`, `seriesType`, `fleetName`, `trendOption`
- display/scoring flags: `preferAlternativeSailNumbers`, `hideDncDiscards`
- summary metrics: `isPreliminary`, `numberOfSailedRaces`, `numberOfDiscards`, `competitorCount`, `scoringSystemName`
- percent scoring detail: `percentRequired` (set when the series uses percent scoring)

### Competitors

`competitors` are returned in ranked order. Each item includes:

- `id`, `rank`, `trend`
- `competitorName`, `boatName`
- `sailNumber`, `alternativeSailNumber`
- `homeClubName` (returned when club data is available for display)
- `totalPoints`
- `url`

### Optional include sections

- `races` appears only for `?include=races`
  - each race includes: `id`, `dateUtc`, `order`, `state`, `name`, `url`, `htmlUrl`
  - weather/header fields: `windSpeed`, `windSpeedUnits`, `windDirectionDegrees`, `weatherIcon`
  - the items are the results columns. In an event run in heats (HMS) a column is a RaceSet
    (an MYA race): `id` and `raceSetId` are the RaceSet's id, `raceSetNumber` its number, and
    `url` and `htmlUrl` are null; its heats are in `starts` (`id`, `startName`, `startRank`,
    `state`, `url`, `htmlUrl`), each a race with its own race detail. These fields are left out
    for other races.
  - competitor results in a RaceSet column include `startName`, the heat the boat was scored in
  - in an SHRS event a RaceSet column also has `stage`, `Qualifying` or `Final`, and is named
    "Race 2" or "Final 1". A finals column covers every fleet that sailed it; its `starts` are the
    fleets (`startName` "Gold", `startRank` 1), and competitor results in it leave `startName` out
- `scoreCodesUsed` appears only for `?include=races`
  - each score code item includes: `code`, `description`, `formula`

## Race Detail

`GET /api/public/v1/clubs/{clubInitials}/races/{raceId}`

Response contract: `PublicRaceDetailResponseDto`

Fields include:

- identity: `id`, `clubInitials`, `name`
- timing/state: `dateUtc`, `order`, `state`
- RaceSet start (an HMS heat), when set: `raceSetId`, `startName` (e.g. "A"), `startRank` (1 = top
  heat; not the sailing order)
- text/meta: `description`, `htmlUrl`, `updatedUtc`, `updatedBy`
- weather/header values: `windSpeed`, `windSpeedUnits`, `windDirectionDegrees`, `weatherIcon`

## Error Contract

All public API errors should be produced with shared helper methods in `PublicApiControllerBase`.

Example 404:

```json
{
  "type": "https://httpstatuses.com/404",
  "title": "Not Found",
  "status": 404,
  "detail": "Series was not found for the provided route.",
  "instance": "/api/public/v1/clubs/abc/seasons/2026/series/spring",
  "traceId": "00-9b5...",
  "errorCode": "series_not_found"
}
```

## Access and versioning

- The public API (`/api/public/v1/*`) is anonymous and read-only. The private API (other
  `/api/*` controllers) keeps JWT and policy authorization.
- Hidden clubs are left out of the clubs index, but a known route to their content still
  answers, as the HTML pages do.
- Within v1, fields are only added. A breaking contract change goes in `/api/public/v2`.

## Not built yet

- Rate limiting for `/api/public/v1/*`, and an optional API key for a higher quota if abuse
  appears. Basic reads stay anonymous.
- Cache-header tuning for list and detail endpoints.
- `.json` aliases for public pages (`/{clubInitials}/{seasonName}/{seriesName}.json`) and
  `rel="alternate"` JSON links on the matching HTML pages.
