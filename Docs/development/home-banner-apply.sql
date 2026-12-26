-- Same session as home-banner-preview.sql, carousel writes still paused.
START TRANSACTION;
UPDATE Carousels c JOIN BannerMatches b ON b.Id = c.Id
JOIN Entries e ON e.Id = b.GameEntryId AND e.Type = 0 AND e.IsHidden = 0 AND e.Name <> ''
SET c.GameEntryId = b.GameEntryId
WHERE b.Decision = 'MATCH' AND c.GameEntryId IS NULL AND c.Type = 0
  AND c.PublishAt IS NULL AND c.Link = b.Link AND c.Priority = b.Priority;
SELECT ROW_COUNT() AS Linked;
COMMIT;
