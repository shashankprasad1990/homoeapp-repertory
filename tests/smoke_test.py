#!/usr/bin/env python3
"""Smoke test a running API against a loaded database. Usage: python3 smoke_test.py http://localhost:5080"""
import json, sys, time, urllib.error, urllib.parse, urllib.request

BASE = sys.argv[1].rstrip("/") + "/api/repertory"
failed = 0

def call(path, body=None):
    req = urllib.request.Request(BASE + path, data=None if body is None else json.dumps(body).encode(),
                                 headers={"Content-Type": "application/json"})
    start = time.time()
    try:
        with urllib.request.urlopen(req) as r:
            status, data = r.status, json.load(r)
    except urllib.error.HTTPError as e:
        status, data = e.code, None
    return status, data, int((time.time() - start) * 1000)

def check(name, ok, ms):
    global failed
    failed += not ok
    print(f"{'PASS' if ok else 'FAIL'} {ms:5} ms  {name}")

def get(name, path, expect, test=lambda d: True, body=None):
    s, d, ms = call(path, body)
    check(name, s == expect and (s != 200 or bool(test(d))), ms)
    return d

q = urllib.parse.quote
get("books", "/books", 200, lambda d: {b["abbrev"] for b in d} == {"publicum", "kent-de"})
get("chapters", "/books/publicum/chapters", 200, len)
get("unknown book", "/books/nope/chapters", 404)
hits = get("search en", "/rubrics/search?q=" + q("headache morning") + "&book=publicum", 200, lambda d: d["total"] > 0)
get("search de", "/rubrics/search?q=" + q("Kopfschmerz morgens") + "&book=kent-de", 200, lambda d: d["total"] > 0)
get("search all books", "/rubrics/search?q=fever", 200, lambda d: d["total"] > 0)
get("search chapter filter", f"/rubrics/search?q=pain&book=publicum&chapterId={hits['items'][0]['chapterId']}", 200, lambda d: d["total"] > 0)
get("search page 2", "/rubrics/search?q=pain&page=2&pageSize=5", 200, lambda d: len(d["items"]) == 5)
get("search too short", "/rubrics/search?q=a", 400)
get("search huge page", "/rubrics/search?q=pain&page=999999999", 400)
get("chapterId without book", "/rubrics/search?q=pain&chapterId=1", 400)
a, b = [h for h in get("search for detail", "/rubrics/search?q=thirst&book=publicum&pageSize=100", 200)["items"] if h["remedyCount"] > 3][:2]
get("rubric detail", f"/rubrics/publicum/{a['id']}", 200, lambda d: d["breadcrumb"][-1]["id"] == a["id"] and len(d["remedies"]) == a["remedyCount"])
get("unknown rubric", "/rubrics/publicum/999999999", 404)
found = get("remedy search", "/remedies/search?q=bell", 200, len)
get("remedy wildcard is literal", "/remedies/search?q=" + q("%%"), 200, lambda d: d == [])
get("sql injection is inert", "/remedies/search?q=" + q("x' OR '1'='1"), 200, lambda d: d == [])
get("remedy detail", f"/remedies/{found[0]['id']}", 200, lambda d: d["materiaMedica"] and d["materiaMedica"][0]["sections"])
get("unknown remedy", "/remedies/999999999", 404)
pick = [{"book": "publicum", "rubricId": a["id"], "weight": 2}, {"book": "publicum", "rubricId": b["id"]}]
def ranked(d):
    keys = [(r["coverage"], r["totalScore"]) for r in d["remedies"]]
    weights = {p["rubricId"]: p.get("weight", 1) for p in pick}
    return keys == sorted(keys, reverse=True) and all(
        r["totalScore"] == sum(m["grade"] * weights[m["rubricId"]] for m in r["matches"]) and r["coverage"] == len(r["matches"])
        for r in d["remedies"])
get("repertorize", "/repertorize", 200, ranked, {"rubrics": pick})
get("repertorize empty", "/repertorize", 400, body={"rubrics": []})
get("repertorize duplicate", "/repertorize", 400, body={"rubrics": [pick[0], pick[0]]})
get("repertorize bad weight", "/repertorize", 400, body={"rubrics": [{**pick[0], "weight": 9}]})
get("repertorize unknown", "/repertorize", 400, body={"rubrics": [{"book": "publicum", "rubricId": 999999999}]})
get("repertorize null item", "/repertorize", 400, body={"rubrics": [None]})
get("attribution", "/attribution", 200, lambda d: len(d["sources"]) == 3)
print(f"{failed} failed")
sys.exit(failed > 0)
