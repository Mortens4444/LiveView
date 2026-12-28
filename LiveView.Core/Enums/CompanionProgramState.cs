namespace LiveView.Core.Enums
{
    /// <summary>The state of a program that LiveView starts (see CompanionProgram).</summary>
    public enum CompanionProgramState
    {
        /// <summary>LiveView has not started it, e.g. it is turned off in the general options.</summary>
        NotStarted,

        /// <summary>Its process runs, but it cannot be used yet.</summary>
        Starting,

        Running,

        /// <summary>It could not be started, or it has stopped.</summary>
        Failed
    }
}
