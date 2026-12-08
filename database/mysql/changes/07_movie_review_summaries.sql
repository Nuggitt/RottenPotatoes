-- Ændring 07: AI-genererede resuméer af en films anmeldelser (AI-berigelse).
--
-- API'et samler filmens anmeldelser og ratings, sender dem til en lokal Ollama-model og gemmer
-- resultatet her. Resuméet er en del af domænemodellen: det læses fra tabellen uden et nyt
-- AI-kald, og det slettes sammen med filmen (ON DELETE CASCADE).
--
-- Én række pr. film (MovieId er både primærnøgle og fremmednøgle, 1:1 med Movies).
-- En ny generering erstatter den forrige.
--
-- Kør:  make db-apply FILE=database/mysql/changes/07_movie_review_summaries.sql
-- Kan køres igen uden at ændre data (tabellen oprettes kun, hvis den mangler).

USE rotten_potatoes;

CREATE TABLE IF NOT EXISTS MovieReviewSummaries (
  MovieId     int unsigned NOT NULL,
  Summary     text NOT NULL,
  Praise      text NOT NULL,
  Criticism   text NOT NULL,
  ReviewCount int unsigned NOT NULL,
  Model       varchar(100) NOT NULL,
  GeneratedAt datetime NOT NULL,
  PRIMARY KEY (MovieId),
  CONSTRAINT FK_MovieReviewSummaries_Movies FOREIGN KEY (MovieId) REFERENCES Movies (Id) ON DELETE CASCADE,
  CONSTRAINT CK_MovieReviewSummaries_ReviewCount CHECK (ReviewCount > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
