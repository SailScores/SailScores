# Custom competitor fields

A club can define its own competitor fields, such as a club membership number or a boat's
rating certificate, and show them as columns in series results. Clubs that don't turn the
feature on see nothing of it.

## How it works

- **Turning it on.** "Enable Custom Competitor Fields" in Club Settings (`Admin/Edit`) sets
  `Clubs.EnableCustomCompetitorFields`. The field list is managed by club admins in
  `CompetitorFieldController`.
- **Definitions** (`CompetitorFieldDefinition`) belong to a club: a name, a display header, a
  data type (`Text` or `Number`) and a display order. A definition can be made inactive rather
  than deleted; inactive fields don't appear in results.
- **Values** (`CompetitorFieldValue`) are entered on the competitor edit page. Each value can
  have an optional `EffectiveFrom` and `EffectiveTo` date, both inclusive, so a value can change
  partway through a season.
- **Results views** (`SeriesResultsTemplateCustomField`) choose which fields a view shows, with
  the same visibility options as other competitor columns. The column header comes from the
  field definition, not the view.

## Which value a series shows

`SeriesService` looks at the dates of the races in the series where the competitor has a score
(any score, coded ones included), and finds the value in effect on each date:

- one distinct value across those dates: that value is shown;
- more than one: the cell shows `-multiple-`;
- none: the cell is blank.

Values are compared without regard to case, so the same value entered in two date ranges shows
once.
