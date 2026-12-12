namespace LxH.Notch.Services;

/// <summary>Rate-limits battery alerts to once per discharge threshold.</summary>
public sealed class BatteryAlertService
{
    private bool _lowShown;
    private bool _criticalShown;

    public void Check(int percent, bool onAcPower, NotificationCenterService notifications)
    {
        if (percent is < 0 or > 100) return;

        if (onAcPower)
        {
            _lowShown = false;
            _criticalShown = false;
            return;
        }

        if (percent <= 10 && !_criticalShown)
        {
            _criticalShown = true;
            _lowShown = true;
            notifications.Add("Critical battery", $"Battery is at {percent}%. Connect the charger.", "Critical");
        }
        else if (percent <= 20 && !_lowShown)
        {
            _lowShown = true;
            notifications.Add("Low battery", $"Battery is at {percent}%. Consider connecting the charger.", "Warning");
        }

        // Allow a fresh alert after the battery has recovered without being plugged in.
        if (percent >= 25) _lowShown = false;
        if (percent >= 15) _criticalShown = false;
    }
}