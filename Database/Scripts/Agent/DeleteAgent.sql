DELETE FROM VideoSources WHERE AgentId = @Id;

DELETE FROM Agents WHERE Id = @Id;