UPDATE TemplateProcesses SET
    AgentId = @AgentId,
    TemplateId = @TemplateId,
    ProcessName = @ProcessName,
    ProcessParameters = @ProcessParameters
WHERE Id = @Id;