# Homoeapp repertory API

## Load the data
Needs PostgreSQL 16+, psql, Python 3 and `oorep.sql.gz` from https://github.com/nondeterministic/oorep

    DATABASE_URL=postgresql://user:pass@localhost:5432/homoeo db/load.sh oorep.sql.gz

**This drops and rebuilds the `repertory` schema.** Keep app data (users, saved cases) in another schema.
The load user must be able to create the `pg_trgm` extension. Only whitelisted OOREP tables are read.

## Run
    cd api
    ConnectionStrings__Repertory="Host=...;Database=homoeo;Username=...;Password=..." dotnet run --urls http://localhost:5080
    python3 ../tests/smoke_test.py http://localhost:5080

OpenAPI: `/openapi/v1.json`. Health: `/healthz`.

## Settings
- `Auth__Authority` (Keycloak realm URL) and `Auth__Audience`: set the authority to require a JWT. Empty means public.
- `RateLimit__PerMinute`: per client IP, per instance. Trusts one proxy hop (Cloud Run). Change this if you add a load balancer.

## Notes
- Data access is plain Npgsql, not EF Core: the API is read-only and relies on full-text search and recursive SQL.
- The output cache is in memory. Restart or redeploy after reloading data.
- Materia medica text marks emphasis with `*asterisks*`, and includes "Dose" sections.
- Before release: in-app attribution and the client's legal check of the GPL terms.
