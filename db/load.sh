#!/usr/bin/env bash
# Usage: DATABASE_URL=postgresql://user:pass@host/db ./load.sh path/to/oorep.sql.gz
set -euo pipefail
dir="$(cd "$(dirname "$0")" && pwd)"
q() { psql "$DATABASE_URL" -q -v ON_ERROR_STOP=1 "$@"; }
python3 "$dir/import_oorep.py" "$1"
q --single-transaction -f "$dir/schema.sql" -f "$dir/transform.sql" -f "$dir/indexes.sql"
q -c "DROP SCHEMA oorep_staging CASCADE" -c "ANALYZE"
