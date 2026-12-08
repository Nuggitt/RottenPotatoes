-- Tabellenes DDL kommer fra Mandatory 1-dumpet, uden udviklingsdata.
-- Kør kun i det isolerede integrationstestprojekt. De normale ændringsscripts køres bagefter.
USE rotten_potatoes;
SET FOREIGN_KEY_CHECKS = 0;

CREATE TABLE `Actors` (
  `Id` int unsigned NOT NULL AUTO_INCREMENT,
  `Name` varchar(150) NOT NULL,
  `DateOfBirth` date DEFAULT NULL,
  `Biography` text,
  PRIMARY KEY (`Id`),
  KEY `IX_Actors_Name` (`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Awards` (
  `Id` smallint unsigned NOT NULL AUTO_INCREMENT,
  `Name` varchar(150) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_Awards_Name` (`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Directors` (
  `Id` int unsigned NOT NULL AUTO_INCREMENT,
  `Name` varchar(150) NOT NULL,
  `DateOfBirth` date DEFAULT NULL,
  `Biography` text,
  PRIMARY KEY (`Id`),
  KEY `IX_Directors_Name` (`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Genres` (
  `Id` smallint unsigned NOT NULL AUTO_INCREMENT,
  `Name` varchar(100) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_Genres_Name` (`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `MovieActors` (
  `MovieId` int unsigned NOT NULL,
  `ActorId` int unsigned NOT NULL,
  PRIMARY KEY (`MovieId`,`ActorId`),
  KEY `IX_MovieActors_ActorId` (`ActorId`),
  CONSTRAINT `FK_MovieActors_Actors` FOREIGN KEY (`ActorId`) REFERENCES `Actors` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_MovieActors_Movies` FOREIGN KEY (`MovieId`) REFERENCES `Movies` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `MovieAwards` (
  `MovieId` int unsigned NOT NULL,
  `AwardId` smallint unsigned NOT NULL,
  PRIMARY KEY (`MovieId`,`AwardId`),
  KEY `IX_MovieAwards_AwardId` (`AwardId`),
  CONSTRAINT `FK_MovieAwards_Awards` FOREIGN KEY (`AwardId`) REFERENCES `Awards` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_MovieAwards_Movies` FOREIGN KEY (`MovieId`) REFERENCES `Movies` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `MovieDirectors` (
  `MovieId` int unsigned NOT NULL,
  `DirectorId` int unsigned NOT NULL,
  PRIMARY KEY (`MovieId`,`DirectorId`),
  KEY `IX_MovieDirectors_DirectorId` (`DirectorId`),
  CONSTRAINT `FK_MovieDirectors_Directors` FOREIGN KEY (`DirectorId`) REFERENCES `Directors` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_MovieDirectors_Movies` FOREIGN KEY (`MovieId`) REFERENCES `Movies` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `MovieGenres` (
  `MovieId` int unsigned NOT NULL,
  `GenreId` smallint unsigned NOT NULL,
  PRIMARY KEY (`MovieId`,`GenreId`),
  KEY `IX_MovieGenres_GenreId` (`GenreId`),
  CONSTRAINT `FK_MovieGenres_Genres` FOREIGN KEY (`GenreId`) REFERENCES `Genres` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_MovieGenres_Movies` FOREIGN KEY (`MovieId`) REFERENCES `Movies` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `MovieStreamingServices` (
  `MovieId` int unsigned NOT NULL,
  `StreamingServiceId` smallint unsigned NOT NULL,
  PRIMARY KEY (`MovieId`,`StreamingServiceId`),
  KEY `IX_MovieStreamingServices_ServiceId` (`StreamingServiceId`),
  CONSTRAINT `FK_MovieStreamingServices_Movies` FOREIGN KEY (`MovieId`) REFERENCES `Movies` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_MovieStreamingServices_Services` FOREIGN KEY (`StreamingServiceId`) REFERENCES `StreamingServices` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Movies` (
  `Id` int unsigned NOT NULL AUTO_INCREMENT,
  `Title` varchar(255) NOT NULL,
  `Duration` smallint unsigned DEFAULT NULL,
  `ReleaseDate` date DEFAULT NULL,
  `Resume` text,
  `Language` varchar(50) DEFAULT NULL,
  `AgeRating` varchar(20) DEFAULT NULL,
  `CreatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `UpdatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  `AverageRating` decimal(4,2) NOT NULL DEFAULT '0.00',
  PRIMARY KEY (`Id`),
  KEY `IX_Movies_Title` (`Title`),
  KEY `IX_Movies_ReleaseDate` (`ReleaseDate`),
  CONSTRAINT `CK_Movies_Duration` CHECK (((`Duration` is null) or (`Duration` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Ratings` (
  `Id` bigint unsigned NOT NULL AUTO_INCREMENT,
  `UserId` bigint unsigned NOT NULL,
  `MovieId` int unsigned DEFAULT NULL,
  `SeriesId` int unsigned DEFAULT NULL,
  `Score` decimal(3,1) NOT NULL,
  `CreatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `UpdatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_Ratings_User_Movie` (`UserId`,`MovieId`),
  UNIQUE KEY `UQ_Ratings_User_Series` (`UserId`,`SeriesId`),
  KEY `IX_Ratings_MovieId` (`MovieId`),
  KEY `IX_Ratings_SeriesId` (`SeriesId`),
  CONSTRAINT `FK_Ratings_Movies` FOREIGN KEY (`MovieId`) REFERENCES `Movies` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_Ratings_Series` FOREIGN KEY (`SeriesId`) REFERENCES `Series` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_Ratings_Users` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `CK_Ratings_ExactlyOneTarget` CHECK ((((`MovieId` is not null) and (`SeriesId` is null)) or ((`MovieId` is null) and (`SeriesId` is not null)))),
  CONSTRAINT `CK_Ratings_Score` CHECK (((`Score` >= 0.0) and (`Score` <= 10.0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Reviews` (
  `Id` bigint unsigned NOT NULL AUTO_INCREMENT,
  `RatingId` bigint unsigned NOT NULL,
  `Content` text NOT NULL,
  `CreatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `UpdatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_Reviews_RatingId` (`RatingId`),
  CONSTRAINT `FK_Reviews_Ratings` FOREIGN KEY (`RatingId`) REFERENCES `Ratings` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `CK_Reviews_Content` CHECK ((char_length(trim(`Content`)) > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Series` (
  `Id` int unsigned NOT NULL AUTO_INCREMENT,
  `Title` varchar(255) NOT NULL,
  `ReleaseDate` date DEFAULT NULL,
  `Resume` text,
  `Language` varchar(50) DEFAULT NULL,
  `AgeRating` varchar(20) DEFAULT NULL,
  `Seasons` smallint unsigned DEFAULT NULL,
  `Episodes` smallint unsigned DEFAULT NULL,
  `CreatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `UpdatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`Id`),
  KEY `IX_Series_Title` (`Title`),
  KEY `IX_Series_ReleaseDate` (`ReleaseDate`),
  CONSTRAINT `CK_Series_Episodes` CHECK (((`Episodes` is null) or (`Episodes` >= 0))),
  CONSTRAINT `CK_Series_Seasons` CHECK (((`Seasons` is null) or (`Seasons` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `SeriesActors` (
  `SeriesId` int unsigned NOT NULL,
  `ActorId` int unsigned NOT NULL,
  PRIMARY KEY (`SeriesId`,`ActorId`),
  KEY `IX_SeriesActors_ActorId` (`ActorId`),
  CONSTRAINT `FK_SeriesActors_Actors` FOREIGN KEY (`ActorId`) REFERENCES `Actors` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_SeriesActors_Series` FOREIGN KEY (`SeriesId`) REFERENCES `Series` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `SeriesAwards` (
  `SeriesId` int unsigned NOT NULL,
  `AwardId` smallint unsigned NOT NULL,
  PRIMARY KEY (`SeriesId`,`AwardId`),
  KEY `IX_SeriesAwards_AwardId` (`AwardId`),
  CONSTRAINT `FK_SeriesAwards_Awards` FOREIGN KEY (`AwardId`) REFERENCES `Awards` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_SeriesAwards_Series` FOREIGN KEY (`SeriesId`) REFERENCES `Series` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `SeriesDirectors` (
  `SeriesId` int unsigned NOT NULL,
  `DirectorId` int unsigned NOT NULL,
  PRIMARY KEY (`SeriesId`,`DirectorId`),
  KEY `IX_SeriesDirectors_DirectorId` (`DirectorId`),
  CONSTRAINT `FK_SeriesDirectors_Directors` FOREIGN KEY (`DirectorId`) REFERENCES `Directors` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_SeriesDirectors_Series` FOREIGN KEY (`SeriesId`) REFERENCES `Series` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `SeriesGenres` (
  `SeriesId` int unsigned NOT NULL,
  `GenreId` smallint unsigned NOT NULL,
  PRIMARY KEY (`SeriesId`,`GenreId`),
  KEY `IX_SeriesGenres_GenreId` (`GenreId`),
  CONSTRAINT `FK_SeriesGenres_Genres` FOREIGN KEY (`GenreId`) REFERENCES `Genres` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_SeriesGenres_Series` FOREIGN KEY (`SeriesId`) REFERENCES `Series` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `SeriesStreamingServices` (
  `SeriesId` int unsigned NOT NULL,
  `StreamingServiceId` smallint unsigned NOT NULL,
  PRIMARY KEY (`SeriesId`,`StreamingServiceId`),
  KEY `IX_SeriesStreamingServices_ServiceId` (`StreamingServiceId`),
  CONSTRAINT `FK_SeriesStreamingServices_Series` FOREIGN KEY (`SeriesId`) REFERENCES `Series` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_SeriesStreamingServices_Services` FOREIGN KEY (`StreamingServiceId`) REFERENCES `StreamingServices` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `StreamingServices` (
  `Id` smallint unsigned NOT NULL AUTO_INCREMENT,
  `Name` varchar(100) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_StreamingServices_Name` (`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `UserActivity` (
  `Id` bigint unsigned NOT NULL AUTO_INCREMENT,
  `UserId` bigint unsigned NOT NULL,
  `ActivityType` varchar(50) NOT NULL,
  `ActivityAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`Id`),
  KEY `IX_UserActivity_ActivityAt` (`ActivityAt`),
  KEY `IX_UserActivity_UserId` (`UserId`),
  CONSTRAINT `FK_UserActivity_Users` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `UserActivityArchive` (
  `Id` bigint unsigned NOT NULL,
  `UserId` bigint unsigned NOT NULL,
  `ActivityType` varchar(50) NOT NULL,
  `ActivityAt` datetime NOT NULL,
  `ArchivedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`Id`),
  KEY `IX_UserActivityArchive_ActivityAt` (`ActivityAt`),
  KEY `IX_UserActivityArchive_UserId` (`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Users` (
  `Id` bigint unsigned NOT NULL AUTO_INCREMENT,
  `Username` varchar(50) NOT NULL,
  `Email` varchar(255) NOT NULL,
  `PasswordHash` varchar(255) NOT NULL,
  `CreatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `UpdatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_Users_Username` (`Username`),
  UNIQUE KEY `UQ_Users_Email` (`Email`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

SET FOREIGN_KEY_CHECKS = 1;

DELIMITER $$

CREATE FUNCTION GetAverageMovieRating(p_MovieId INT UNSIGNED) RETURNS DECIMAL(4,2)
READS SQL DATA
BEGIN
    DECLARE v_AverageRating DECIMAL(4,2);
    SELECT AVG(Score) INTO v_AverageRating FROM Ratings WHERE MovieId = p_MovieId;
    RETURN COALESCE(v_AverageRating, 0.00);
END$$

CREATE FUNCTION GetAverageSeriesRating(p_SeriesId INT UNSIGNED) RETURNS DECIMAL(4,2)
READS SQL DATA
BEGIN
    DECLARE v_AverageRating DECIMAL(4,2);
    SELECT AVG(Score) INTO v_AverageRating FROM Ratings WHERE SeriesId = p_SeriesId;
    RETURN COALESCE(v_AverageRating, 0.00);
END$$

CREATE TRIGGER AI_Ratings_UpdateMovieAverage
AFTER INSERT ON Ratings
FOR EACH ROW
BEGIN
    IF NEW.MovieId IS NOT NULL THEN
        UPDATE Movies SET AverageRating = GetAverageMovieRating(NEW.MovieId) WHERE Id = NEW.MovieId;
    END IF;
END$$

DELIMITER ;

CREATE VIEW MovieRatingOverview AS
SELECT m.Id AS MovieId, m.Title AS Title, GetAverageMovieRating(m.Id) AS AverageRating,
       (SELECT COUNT(0) FROM Ratings r WHERE r.MovieId = m.Id) AS NumberOfRatings
FROM Movies m;

CREATE VIEW SeriesRatingOverview AS
SELECT s.Id AS SeriesId, s.Title AS Title, GetAverageSeriesRating(s.Id) AS AverageRating,
       (SELECT COUNT(0) FROM Ratings r WHERE r.SeriesId = s.Id) AS NumberOfRatings
FROM Series s;

INSERT INTO Movies (Id, Title, Duration, Language) VALUES (100, 'Migrated fixture movie', 90, 'English');
INSERT INTO Genres (Id, Name) VALUES (1, 'Drama');
INSERT INTO MovieGenres (MovieId, GenreId) VALUES (100, 1);
