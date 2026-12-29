-- oorep_staging -> repertory. Run after schema.sql and import_oorep.py, in one transaction.
SET search_path = repertory, public;

INSERT INTO book
SELECT abbrev, title, displaytitle, languag, concat_ws(' ', authorfirstname, authorlastname), yearr, publisher, license
FROM oorep_staging.info;

INSERT INTO chapter SELECT abbrev, id, textt FROM oorep_staging.chapter;

INSERT INTO rubric (book, id, chapter_id, parent_id, text, full_path, note)
SELECT r.abbrev, r.id, r.chapterid, p.id,
       coalesce(nullif(r.path, ''), r.fullpath, ''), coalesce(nullif(r.fullpath, ''), r.path, ''), nullif(r.textt, '')
FROM oorep_staging.rubric r
LEFT JOIN oorep_staging.rubric p ON p.abbrev = r.abbrev AND p.id = r.mother AND p.id <> r.id;

INSERT INTO remedy
SELECT id, nameabbrev, namelong, coalesce(namealt::text[], '{}') FROM oorep_staging.remedy;

-- Duplicates are merged, keeping the highest grade.
INSERT INTO rubric_remedy
SELECT abbrev, rubricid, remedyid, max(weight) FROM oorep_staging.rubricremedy GROUP BY abbrev, rubricid, remedyid;

UPDATE rubric r SET remedy_count = c.n
FROM (SELECT book, rubric_id, count(*) AS n FROM rubric_remedy GROUP BY book, rubric_id) c
WHERE r.book = c.book AND r.id = c.rubric_id;

INSERT INTO mm_book
SELECT id, abbrev, fulltitle, concat_ws(' ', authorfirstname, authorlastname), yearr, publisher,
       coalesce(license, 'Public domain (1906)')
FROM oorep_staging.mminfo;

INSERT INTO mm_chapter
SELECT c.id, c.mminfo_id, r.id, c.heading
FROM oorep_staging.mmchapter c LEFT JOIN remedy r ON r.id = c.remedy_id;

-- Reading order follows the succ_sec_id linked list; anything unreachable goes last, by id.
WITH RECURSIVE s AS (SELECT id, mmchapter_id AS ch, succ_sec_id AS succ FROM oorep_staging.mmsection),
walk AS (
    SELECT h.id, h.ch, h.succ, 1 AS pos FROM s h
    WHERE NOT EXISTS (SELECT 1 FROM s p WHERE p.succ = h.id AND p.ch = h.ch)
  UNION ALL
    SELECT n.id, n.ch, n.succ, w.pos + 1 FROM walk w JOIN s n ON n.id = w.succ AND n.ch = w.ch
) CYCLE id SET looped USING visited,
ordered AS (SELECT id, min(pos) AS pos FROM walk WHERE NOT looped GROUP BY id)
INSERT INTO mm_section
SELECT m.id, m.mmchapter_id, m.parent_sec_id, m.depth,
       row_number() OVER (PARTITION BY m.mmchapter_id ORDER BY o.pos NULLS LAST, m.id),
       m.heading, m.content
FROM oorep_staging.mmsection m LEFT JOIN ordered o USING (id);

-- Fail the whole transaction if anything loaded empty.
DO $$ BEGIN
  IF NOT EXISTS (SELECT 1 FROM repertory.rubric_remedy) OR NOT EXISTS (SELECT 1 FROM repertory.mm_section) THEN
    RAISE EXCEPTION 'repertory load is incomplete';
  END IF;
END $$;
