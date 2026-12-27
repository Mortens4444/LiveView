DECLARE @DeletedGroups TABLE (Id INT NOT NULL PRIMARY KEY);

WITH GroupTree AS (
    SELECT Id FROM Groups WHERE Id = @Id
    UNION ALL
    SELECT Groups.Id FROM Groups INNER JOIN GroupTree ON Groups.ParentGroupId = GroupTree.Id
)
INSERT INTO @DeletedGroups (Id) SELECT Id FROM GroupTree;

UPDATE Users
    SET NeededSecondaryLogonPriority = 100
WHERE Id IN (
    SELECT UserId
    FROM GroupMembers
    WHERE GroupId IN (SELECT Id FROM @DeletedGroups)
);

DELETE FROM Groups WHERE Id IN (SELECT Id FROM @DeletedGroups);