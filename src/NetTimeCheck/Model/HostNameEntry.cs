namespace NetTimeCheck
{
    /// <summary>
    /// One host: the operator's name plus whether the host is a control-room PC.
    /// </summary>
    public sealed class HostNameEntry
    {
        public HostNameEntry(string name, bool controlRoom)
        {
            Name = name ?? string.Empty;
            ControlRoom = controlRoom;
        }

        public string Name { get; }
        public bool ControlRoom { get; }
    }
}
