namespace LiveView.Core.Services.Sound
{
    /// <summary>A microphone, or something else that Windows records from (e.g. a virtual cable), see <see cref="SoundCapture.GetMicrophones"/>.</summary>
    /// <param name="Id">The one of Windows; empty: always the default one.</param>
    public sealed record Microphone(string Id, string Name, bool IsDefault)
    {
        public override string ToString()
        {
            return Name;
        }
    }
}
