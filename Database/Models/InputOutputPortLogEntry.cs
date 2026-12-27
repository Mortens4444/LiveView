using Mtf.Extensions.Interfaces;
using System;

namespace Database.Models
{
    public class InputOutputPortLogEntry : IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
    {
        public int Id { get; set; }

        public int DeviceId { get; set; }

        public int UserId { get; set; }

        public DateTime Date { get; set; }

        public string Note { get; set; }

        public int PortNumber { get; set; }

        public int State { get; set; }
    }
}
