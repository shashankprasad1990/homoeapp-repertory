SET search_path = repertory, public;
CREATE INDEX ix_rubric_tsv ON rubric USING gin (tsv);
CREATE INDEX ix_rubric_parent ON rubric (book, parent_id);
CREATE INDEX ix_rubric_chapter ON rubric (book, chapter_id);
CREATE INDEX ix_rubric_remedy_remedy ON rubric_remedy (remedy_id);
CREATE INDEX ix_remedy_name_trgm ON remedy USING gin (name gin_trgm_ops);
CREATE INDEX ix_remedy_abbrev_trgm ON remedy USING gin (abbrev gin_trgm_ops);
CREATE INDEX ix_mm_chapter_remedy ON mm_chapter (remedy_id);
CREATE INDEX ix_mm_section_order ON mm_section (chapter_id, sort_order);
