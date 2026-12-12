using System.Windows.Threading;
namespace LxH.Notch.Services;
public sealed class FocusTimerService
{
 private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromSeconds(1)};
 public int RemainingSeconds{get;private set;} public bool Running{get;private set;}
 public event Action<string>? Tick;
 public FocusTimerService(){_timer.Tick+=(_,_)=>{if(RemainingSeconds>0)RemainingSeconds--;else Stop();Tick?.Invoke(Display);};}
 public string Display=>$"{RemainingSeconds/60:00}:{RemainingSeconds%60:00}";
 public void Start(int minutes){RemainingSeconds=Math.Clamp(minutes,1,240)*60;Running=true;_timer.Start();Tick?.Invoke(Display);}
 public void Stop(){_timer.Stop();Running=false;Tick?.Invoke(Display);}
}
