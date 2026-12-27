using Database.Enums;
using Mtf.Extensions.Interfaces;

namespace Database.Models
{
    public class InputOutputPort : IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
    {
        public int Id { get; set; }

        public int DeviceId { get; set; }

        public int PortNumber { get; set; }

        public string Name { get; set; }

        public string FriendlyName { get; set; }

        public PortDirection Direction { get; set; }

        public int State { get; set; }

        public int MinTriggerTime { get; set; }

        public int MaxCount { get; set; }

        public override string ToString()
        {
            return FriendlyName ?? Name;
        }
    }
}
