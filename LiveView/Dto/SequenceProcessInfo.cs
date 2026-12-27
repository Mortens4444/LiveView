using LiveView.Core.Dto;
using System;
using System.Net.Sockets;

namespace LiveView.Dto;

public class SequenceProcessInfo
{
    public Database.Models.Agent Agent { get; set; }

    public Socket SequenceSocket { get; set; }

    public int UserId { get; set; }

    public int? SequenceId { get; set; }

    public int DisplayId { get; set; }

    public bool IsMdi { get; set; }

    public int ProcessId { get; set; }

    public bool IsLocalSequence => Agent == null;

    /// <summary>
    /// The display of an agent is found by the agent and not by its address (<see cref="GetDisplayId"/>): the agent has another port
    /// after every reconnection, but its sequences go on.
    /// </summary>
    public bool IsShownOn(DisplayDto display)
    {
        if (display == null)
        {
            return false;
        }

        return Agent != null && display.AgentId != null
            ? Agent.Id == display.AgentId && DisplayId == display.GetId()
            : GetDisplayId() == display.Id;
    }

    public string GetDisplayId()
    {
        return Agent != null ? String.Concat(DisplayId.ToString(), Agent.ServerIp, ":", Agent.AgentPort) : DisplayId.ToString();
    }
}
