namespace LiveView.Services.Calls
{
    public enum PhoneCallState
    {
        /// <summary>LiveView calls the phone, which rings.</summary>
        Calling,

        /// <summary>The phone calls LiveView, which rings.</summary>
        Ringing,

        /// <summary>The sound and the pictures go in both directions.</summary>
        Talking,

        Ended
    }
}
