CREATE EXTENSION IF NOT EXISTS pg_trgm;
DROP SCHEMA IF EXISTS repertory CASCADE;
CREATE SCHEMA repertory;
SET search_path = repertory, public;

CREATE TABLE book (abbrev text PRIMARY KEY, title text NOT NULL, display_title text, language text NOT NULL,
    author text, year int, publisher text, license text);
CREATE TABLE chapter (book text NOT NULL REFERENCES book, id int NOT NULL, name text NOT NULL, PRIMARY KEY (book, id));
CREATE TABLE rubric (
    book text NOT NULL REFERENCES book, id int NOT NULL, chapter_id int NOT NULL, parent_id int,
    text text NOT NULL, full_path text NOT NULL, note text, remedy_count int NOT NULL DEFAULT 0,
    tsv tsvector GENERATED ALWAYS AS (CASE WHEN book = 'kent-de'
        THEN to_tsvector('german'::regconfig, full_path) ELSE to_tsvector('english'::regconfig, full_path) END) STORED,
    PRIMARY KEY (book, id), FOREIGN KEY (book, chapter_id) REFERENCES chapter);
CREATE TABLE remedy (id int PRIMARY KEY, abbrev text NOT NULL, name text NOT NULL, alt_names text[] NOT NULL DEFAULT '{}');
CREATE TABLE rubric_remedy (book text NOT NULL, rubric_id int NOT NULL, remedy_id int NOT NULL REFERENCES remedy,
    grade smallint NOT NULL CHECK (grade BETWEEN 1 AND 4),
    PRIMARY KEY (book, rubric_id, remedy_id), FOREIGN KEY (book, rubric_id) REFERENCES rubric);
CREATE TABLE mm_book (id int PRIMARY KEY, abbrev text NOT NULL, title text, author text, year int, publisher text, license text);
CREATE TABLE mm_chapter (id int PRIMARY KEY, mm_book_id int NOT NULL REFERENCES mm_book, remedy_id int REFERENCES remedy, heading text NOT NULL);
CREATE TABLE mm_section (id int PRIMARY KEY, chapter_id int NOT NULL REFERENCES mm_chapter, parent_id int,
    depth int NOT NULL, sort_order int NOT NULL, heading text NOT NULL, content text);
