#!/usr/bin/env python3
"""Stream oorep.sql.gz into oorep_staging. Only whitelisted tables/books are read; user tables are never touched.
Usage: DATABASE_URL=postgresql://... python3 import_oorep.py oorep.sql.gz"""
import gzip, os, re, subprocess, sys

TABLES = {"info", "chapter", "rubric", "remedy", "rubricremedy", "mminfo", "mmchapter", "mmsection"}
BOOKS = {"publicum", "kent-de"}
MM_BOOK = "boericke"
CREATE = re.compile(r"^CREATE TABLE public\.(\w+) \($")
COPY = re.compile(r"^COPY public\.(\w+) \((.*)\) FROM stdin;$")

def find_mm_ids(dump):
    """mmchapter precedes mminfo in the dump, so the materia medica ids need their own pass."""
    with gzip.open(dump, "rt", encoding="utf-8", newline="\n") as f:
        for line in f:
            m = COPY.match(line.rstrip("\n"))
            if m and m[1] == "mminfo":
                cols = m[2].split(", ")
                ids = set()
                for row in f:
                    if row == "\\.\n": break
                    r = dict(zip(cols, row.rstrip("\n").split("\t")))
                    if r["abbrev"] == MM_BOOK: ids.add(r["id"])
                return ids
    return set()

def main(dump):
    mm_ids = find_mm_ids(dump)
    if not mm_ids: sys.exit(f"{MM_BOOK} not found in dump")
    psql = subprocess.Popen(["psql", os.environ["DATABASE_URL"], "-q", "-v", "ON_ERROR_STOP=1", "--single-transaction"],
                            stdin=subprocess.PIPE, text=True, encoding="utf-8")
    out = psql.stdin
    out.write("DROP SCHEMA IF EXISTS oorep_staging CASCADE; CREATE SCHEMA oorep_staging;\n")
    mm_chapters, seen = set(), set()
    with gzip.open(dump, "rt", encoding="utf-8", newline="\n") as f:
        for line in f:
            text = line.rstrip("\n")
            if (m := CREATE.match(text)):
                body = []
                for l in f:
                    if l.startswith(");"): break
                    body.append(l)
                if m[1] in TABLES:
                    out.write(f"CREATE TABLE oorep_staging.{m[1]} (\n{''.join(body)});\n")
                continue
            if not (m := COPY.match(text)): continue
            table, cols = m[1], m[2].split(", ")
            keep = table in TABLES
            if keep:
                seen.add(table)
                out.write(f"COPY oorep_staging.{table} ({m[2]}) FROM stdin;\n")
            for row in f:
                if row == "\\.\n": break
                if not keep: continue
                v = row.rstrip("\n").split("\t")
                r = dict(zip(cols, v))
                if table in ("info", "chapter", "rubric", "rubricremedy") and r["abbrev"] not in BOOKS: continue
                if table == "mminfo":
                    if r["abbrev"] != MM_BOOK: continue
                if table == "mmchapter":
                    if r["mminfo_id"] not in mm_ids: continue
                    mm_chapters.add(r["id"])
                if table == "mmsection" and r["mmchapter_id"] not in mm_chapters: continue
                out.write(row)
            if keep: out.write("\\.\n")
    if seen != TABLES:
        psql.kill(); sys.exit(f"Missing tables in dump: {TABLES - seen}")
    out.close()
    if psql.wait(): sys.exit("psql failed")

if __name__ == "__main__":
    main(sys.argv[1])
