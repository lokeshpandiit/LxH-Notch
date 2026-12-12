using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
namespace LxH.Notch.Services;
public sealed class ClipboardService : IDisposable
{
 private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromMilliseconds(800)};
 private string _last="";
 public ObservableCollection<string> History{get;}=new();
 public ClipboardService(){_timer.Tick+=(_,_)=>Poll();_timer.Start();}
 private void Poll(){try{if(!Clipboard.ContainsText())return;var value=Clipboard.GetText();if(string.IsNullOrWhiteSpace(value)||value==_last)return;_last=value;History.Insert(0,value.Length>500?value[..500]+"…":value);while(History.Count>50)History.RemoveAt(History.Count-1);}catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}}
 public void Dispose()=>_timer.Stop();
}
