-- Ændring 06: Ret og slet ratings, og låsen på titlen flyttes ind i procedurerne.
--
-- 1. AddMovieRating / AddSeriesRating låser selv titlens række (SELECT ... FOR UPDATE). Før lå
--    låsen i API'et (C#), så kun API'et var beskyttet. Ratings af samme titel kører nu én ad
--    gangen for alle, der kalder procedurerne i en transaktion: ingen deadlocks, når triggerne
--    opdaterer gennemsnittet, og dublet-tjekket er pålideligt.
-- 2. UpdateRating og DeleteRating: ret scoren på sin egen rating, slet sin egen rating
--    (Admin må også slette andres). Begge låser ratingen og dens titel via LockRating.
--    Gennemsnittet genberegnes af de eksisterende triggers AU_/AD_Ratings_Update...Average.
--    Et review slettes sammen med sin rating (FK_Reviews_Ratings ON DELETE CASCADE).
-- 3. Triggers, der logger "RatingUpdated" og "RatingDeleted" i UserActivity, som
--    AI_Ratings_LogUserActivity logger "Rating".
--
-- Låse holdes, til transaktionen slutter (COMMIT/ROLLBACK). Kaldes en procedure uden
-- transaktion (autocommit), slipper MySQL låsen efter hvert statement. Procedurerne kan ikke
-- selv starte en transaktion: START TRANSACTION ville committe den kaldendes transaktion.
-- API'et kalder dem derfor altid i en transaktion.
--
-- Låse-rækkefølge: rating før titel (LockRating) og titel før ny rating (Add...Rating). De to
-- kan ikke vente på hinanden i ring, fordi en ny rating ikke låser eksisterende ratings.
--
-- Kør:  make db-apply FILE=database/mysql/changes/06_rating_procedures.sql
-- Kan køres igen uden at ændre data (procedurer og triggers genoprettes).

USE rotten_potatoes;

DROP PROCEDURE IF EXISTS AddMovieRating;
DROP PROCEDURE IF EXISTS AddSeriesRating;
DROP PROCEDURE IF EXISTS LockRating;
DROP PROCEDURE IF EXISTS UpdateRating;
DROP PROCEDURE IF EXISTS DeleteRating;
DROP TRIGGER IF EXISTS AU_Ratings_LogUserActivity;
DROP TRIGGER IF EXISTS AD_Ratings_LogUserActivity;

DELIMITER ;;

-- Fejltekster er de samme som før, så API'ets oversættelse til 404/409 er uændret.
CREATE PROCEDURE AddMovieRating(
    IN p_UserId BIGINT UNSIGNED,
    IN p_MovieId INT UNSIGNED,
    IN p_Score DECIMAL(3,1)
)
BEGIN
    DECLARE v_MovieId INT UNSIGNED;

    IF p_Score NOT BETWEEN 0.0 AND 10.0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Score must be between 0.0 and 10.0';
    END IF;

    -- Lås filmens række og tjek samtidig, at filmen findes. Skal være første læsning: i
    -- REPEATABLE READ oprettes transaktionens snapshot ved første almindelige SELECT. Kommer
    -- låsen først, ser dublet-tjekket også ratings, som en anden transaktion committede,
    -- mens vi ventede på låsen.
    SELECT Id INTO v_MovieId
    FROM Movies
    WHERE Id = p_MovieId
    FOR UPDATE;

    IF v_MovieId IS NULL THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Movie does not exist';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM Users WHERE Id = p_UserId) THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'User does not exist';
    END IF;

    IF EXISTS (SELECT 1 FROM Ratings WHERE UserId = p_UserId AND MovieId = p_MovieId) THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'User has already rated this movie';
    END IF;

    INSERT INTO Ratings (UserId, MovieId, SeriesId, Score)
    VALUES (p_UserId, p_MovieId, NULL, p_Score);

    SELECT LAST_INSERT_ID() AS RatingId;
END ;;

CREATE PROCEDURE AddSeriesRating(
    IN p_UserId BIGINT UNSIGNED,
    IN p_SeriesId INT UNSIGNED,
    IN p_Score DECIMAL(3,1)
)
BEGIN
    DECLARE v_SeriesId INT UNSIGNED;

    IF p_Score NOT BETWEEN 0.0 AND 10.0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Score must be between 0.0 and 10.0';
    END IF;

    -- Lås seriens række og tjek, at serien findes (se AddMovieRating).
    SELECT Id INTO v_SeriesId
    FROM Series
    WHERE Id = p_SeriesId
    FOR UPDATE;

    IF v_SeriesId IS NULL THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Series does not exist';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM Users WHERE Id = p_UserId) THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'User does not exist';
    END IF;

    IF EXISTS (SELECT 1 FROM Ratings WHERE UserId = p_UserId AND SeriesId = p_SeriesId) THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'User has already rated this series';
    END IF;

    INSERT INTO Ratings (UserId, MovieId, SeriesId, Score)
    VALUES (p_UserId, NULL, p_SeriesId, p_Score);

    SELECT LAST_INSERT_ID() AS RatingId;
END ;;

-- Fælles for UpdateRating og DeleteRating: låser ratingen og derefter dens titel, og
-- returnerer ejeren og titlen i OUT-parametre. Titlen låses som i Add...Rating, så ret, slet
-- og nye ratings af samme titel kører én ad gangen.
CREATE PROCEDURE LockRating(
    IN p_RatingId BIGINT UNSIGNED,
    OUT p_OwnerId BIGINT UNSIGNED,
    OUT p_MovieId INT UNSIGNED,
    OUT p_SeriesId INT UNSIGNED
)
BEGIN
    DECLARE v_LockedId INT UNSIGNED;

    -- SELECT ... INTO uden rækker lader variablerne være uændrede, så de nulstilles først.
    SET p_OwnerId = NULL, p_MovieId = NULL, p_SeriesId = NULL;

    SELECT UserId, MovieId, SeriesId INTO p_OwnerId, p_MovieId, p_SeriesId
    FROM Ratings
    WHERE Id = p_RatingId
    FOR UPDATE;

    IF p_OwnerId IS NULL THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Rating does not exist';
    END IF;

    IF p_MovieId IS NOT NULL THEN
        SELECT Id INTO v_LockedId FROM Movies WHERE Id = p_MovieId FOR UPDATE;
    ELSE
        SELECT Id INTO v_LockedId FROM Series WHERE Id = p_SeriesId FOR UPDATE;
    END IF;
END ;;

-- Retter scoren på brugerens egen rating. AU-triggerne genberegner gennemsnittet og logger.
CREATE PROCEDURE UpdateRating(
    IN p_UserId BIGINT UNSIGNED,
    IN p_RatingId BIGINT UNSIGNED,
    IN p_Score DECIMAL(3,1)
)
BEGIN
    DECLARE v_OwnerId BIGINT UNSIGNED;
    DECLARE v_MovieId INT UNSIGNED;
    DECLARE v_SeriesId INT UNSIGNED;

    IF p_Score NOT BETWEEN 0.0 AND 10.0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Score must be between 0.0 and 10.0';
    END IF;

    CALL LockRating(p_RatingId, v_OwnerId, v_MovieId, v_SeriesId);

    IF v_OwnerId <> p_UserId THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Rating belongs to another user';
    END IF;

    UPDATE Ratings SET Score = p_Score WHERE Id = p_RatingId;
END ;;

-- Sletter en rating (og dens review). Brugeren skal eje ratingen eller have rollen Admin.
-- Rollen læses fra databasen, ikke fra API'ets token, så en fjernet Admin-rolle virker straks.
-- AD-triggerne genberegner gennemsnittet og logger.
CREATE PROCEDURE DeleteRating(
    IN p_UserId BIGINT UNSIGNED,
    IN p_RatingId BIGINT UNSIGNED
)
BEGIN
    DECLARE v_OwnerId BIGINT UNSIGNED;
    DECLARE v_MovieId INT UNSIGNED;
    DECLARE v_SeriesId INT UNSIGNED;
    DECLARE v_Role VARCHAR(20);

    CALL LockRating(p_RatingId, v_OwnerId, v_MovieId, v_SeriesId);

    SELECT r.Name INTO v_Role
    FROM Users AS u
    JOIN Roles AS r ON r.Id = u.RoleId
    WHERE u.Id = p_UserId;

    IF v_Role IS NULL THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'User does not exist';
    END IF;

    IF v_OwnerId <> p_UserId AND v_Role <> 'Admin' THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Rating belongs to another user';
    END IF;

    DELETE FROM Ratings WHERE Id = p_RatingId;
END ;;

DELIMITER ;

-- Aktiviteten logges på ratingens ejer. Sletter en Admin en andens rating, står ejeren
-- derfor som bruger: triggeren kan ikke se, hvem der kaldte (alle kald kommer fra rp_api).
-- Ratings, der slettes via ON DELETE CASCADE (bruger, film eller serie slettet), logges ikke,
-- fordi MySQL ikke kører triggers ved cascade.
CREATE TRIGGER AU_Ratings_LogUserActivity
AFTER UPDATE ON Ratings
FOR EACH ROW
    INSERT INTO UserActivity (UserId, ActivityType, ActivityAt)
    VALUES (NEW.UserId, 'RatingUpdated', NOW());

CREATE TRIGGER AD_Ratings_LogUserActivity
AFTER DELETE ON Ratings
FOR EACH ROW
    INSERT INTO UserActivity (UserId, ActivityType, ActivityAt)
    VALUES (OLD.UserId, 'RatingDeleted', NOW());
