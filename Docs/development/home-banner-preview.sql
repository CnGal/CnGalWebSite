-- MySQL 8.3, after 20261226000000_HomeBannerSchedule.
-- Run in one session while carousel writes are paused. This script only changes
-- temporary tables. Review the results before running home-banner-apply.sql.
DROP TEMPORARY TABLE IF EXISTS BannerMatches;
CREATE TEMPORARY TABLE BannerMatches AS
WITH urls AS (
    SELECT Id, Link, Priority, Note, TRIM(TRAILING '/' FROM
        SUBSTRING_INDEX(SUBSTRING_INDEX(TRIM(Link), '?', 1), '#', 1)) AS path
    FROM Carousels
    WHERE Type = 0 AND GameEntryId IS NULL AND PublishAt IS NULL
), candidates AS (
    SELECT urls.*, CASE WHEN LOWER(path) REGEXP
        '^(https?://(www[.])?cngal[.]org/|/?)entries/index/[1-9][0-9]{0,9}$'
        THEN CAST(SUBSTRING_INDEX(path, '/', -1) AS UNSIGNED) END AS game
    FROM urls
)
SELECT c.Id, c.Link, c.Priority, c.Note, e.Id AS GameEntryId, e.Name,
    CASE WHEN c.game IS NULL THEN 'MANUAL_LINK'
         WHEN e.Id IS NULL THEN 'UNAVAILABLE_GAME'
         WHEN COUNT(*) OVER (PARTITION BY c.game) > 1
              OR EXISTS (SELECT 1 FROM Carousels a WHERE a.GameEntryId = c.game)
              THEN 'DUPLICATE_GAME'
         ELSE 'MATCH' END AS Decision
FROM candidates c LEFT JOIN Entries e
    ON e.Id = c.game AND e.Type = 0 AND e.IsHidden = 0 AND e.Name <> '';

SELECT COUNT(*) AS HomeRows, SUM(Priority < 0) AS DisabledRows,
       SUM(GameEntryId IS NOT NULL) AS LinkedRows FROM Carousels WHERE Type = 0;
SELECT * FROM BannerMatches ORDER BY Priority DESC, Id DESC;
