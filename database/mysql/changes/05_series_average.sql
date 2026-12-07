-- Ændring 05: Series.AverageRating holdes opdateret af triggers, ligesom Movies.AverageRating.
--
-- Før blev seriers gennemsnit beregnet ved hver forespørgsel (AVG over Ratings), mens film
-- havde det gemt. Nu er film og serier ens:
--   Kolonne:   Movies.AverageRating            Series.AverageRating
--   INSERT:    AI_Ratings_UpdateMovieAverage    AI_Ratings_UpdateSeriesAverage
--   UPDATE:    AU_Ratings_UpdateMovieAverage    AU_Ratings_UpdateSeriesAverage
--   DELETE:    AD_Ratings_UpdateMovieAverage    AD_Ratings_UpdateSeriesAverage
--   Function:  GetAverageMovieRating            GetAverageSeriesRating
--
-- Kolonnen er en bevidst undtagelse fra 3NF (samme begrundelse som Movies.AverageRating):
-- lister kan sorteres efter gennemsnit uden at beregne det for hver serie.
--
-- Begrænsning (som i 04): MySQL kører ikke triggers ved ON DELETE CASCADE. Slettes en bruger,
-- genberegnes gennemsnittet ikke for de film og serier, brugeren havde ratet.
--
-- Kør:  make db-apply FILE=database/mysql/changes/05_series_average.sql
-- Kan køres igen: kolonnen tilføjes kun, hvis den mangler, triggerne genoprettes, og
-- gennemsnittene beregnes forfra ud fra Ratings.

USE rotten_potatoes;

-- Series.AverageRating. MySQL har ikke "ADD COLUMN IF NOT EXISTS", så kolonnen tilføjes kun,
-- hvis den mangler (samme mønster som 02_roles.sql). Samme type og default som i Movies.
SET @has_average_column := (
  SELECT COUNT(*) FROM information_schema.COLUMNS
  WHERE TABLE_SCHEMA = 'rotten_potatoes' AND TABLE_NAME = 'Series' AND COLUMN_NAME = 'AverageRating'
);
SET @add_average_column := IF(@has_average_column = 0,
  'ALTER TABLE Series ADD COLUMN AverageRating decimal(4,2) NOT NULL DEFAULT 0.00',
  'DO 0');
PREPARE stmt FROM @add_average_column;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

DROP TRIGGER IF EXISTS AI_Ratings_UpdateSeriesAverage;
DROP TRIGGER IF EXISTS AU_Ratings_UpdateSeriesAverage;
DROP TRIGGER IF EXISTS AD_Ratings_UpdateSeriesAverage;

-- Efter en ny rating genberegnes serien. Film-ratings har SeriesId = NULL og matcher ingen serie.
CREATE TRIGGER AI_Ratings_UpdateSeriesAverage
AFTER INSERT ON Ratings
FOR EACH ROW
    UPDATE Series
    SET AverageRating = GetAverageSeriesRating(Id)
    WHERE Id = NEW.SeriesId;

-- Efter en rettet rating genberegnes både den nye og den gamle serie. De er den samme serie,
-- medmindre ratingen er flyttet.
CREATE TRIGGER AU_Ratings_UpdateSeriesAverage
AFTER UPDATE ON Ratings
FOR EACH ROW
    UPDATE Series
    SET AverageRating = GetAverageSeriesRating(Id)
    WHERE Id IN (OLD.SeriesId, NEW.SeriesId);

-- Efter en slettet rating genberegnes serien, den hørte til (ingen, hvis det var en film-rating).
CREATE TRIGGER AD_Ratings_UpdateSeriesAverage
AFTER DELETE ON Ratings
FOR EACH ROW
    UPDATE Series
    SET AverageRating = GetAverageSeriesRating(Id)
    WHERE Id = OLD.SeriesId;

-- Udfyld gennemsnittene for eksisterende data. Movies er med, fordi Movies.AverageRating er
-- 0.00 for alle film i testdataene: ratings blev indsat, før AI-triggeren fandtes.
-- "UpdatedAt = UpdatedAt" bevarer tidspunktet for sidste redigering; ellers ville
-- ON UPDATE CURRENT_TIMESTAMP sætte det til nu for alle rækker.
UPDATE Series SET AverageRating = GetAverageSeriesRating(Id), UpdatedAt = UpdatedAt;
UPDATE Movies SET AverageRating = GetAverageMovieRating(Id), UpdatedAt = UpdatedAt;
