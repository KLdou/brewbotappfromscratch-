# Brew plan resource fixture batch

`BrewPlanResourcesFixtureBatchFactory` creates a fresh, disconnected `NpgsqlBatch` containing
one parameterized `INSERT` for each accepted resource fact. It adds two water profiles, eight
equipment snapshots, eight water groups, five treatment ingredients, and five water-addition
links in dependency order. Every scalar value and explicit column is copied from
`BrewPlanResourcesFixtureData`; nullable values remain SQL nulls and numeric zeroes remain zero.

The batch factory does not create or open a connection, execute commands, alter existing fixture
rows, or register maintenance behavior. Any later maintenance operation must independently
validate ownership and database state before deciding whether to execute these commands.
