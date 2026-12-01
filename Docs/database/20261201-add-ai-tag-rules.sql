CREATE TABLE `AiTagRules` (
    `TagId` int NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    CONSTRAINT `PK_AiTagRules` PRIMARY KEY (`TagId`),
    CONSTRAINT `FK_AiTagRules_Tags_TagId`
        FOREIGN KEY (`TagId`) REFERENCES `Tags` (`Id`) ON DELETE CASCADE
) CHARACTER SET=utf8mb4;
