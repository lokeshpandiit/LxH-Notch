using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LxH.Notch.Models;
using LxH.Notch.Services;
namespace LxH.Notch.Views;
public partial class NotchWindow : Window
{
 private readonly SettingsService _settingsService=new();
 private readonly ClipboardService _clipboard=new();
 private readonly SystemMetricsService _metrics=new();
 private readonly FocusTimerService _focus=new();
 private readonly DispatcherTimer _uiTimer=new(){Interval=TimeSpan.FromSeconds(1)};
 private readonly DispatcherTimer _blinkTimer=new(){Interval=TimeSpan.FromMilliseconds(4200)};
 private NotchSettings _settings; private bool _expanded;
 public NotchWindow(){InitializeComponent();_settings=_settingsService.Load();_focus.Tick+=s=>Dispatcher.Invoke(()=>FocusText.Text=s);_uiTimer.Tick+=(_,_)=>RefreshUi();_uiTimer.Start();_blinkTimer.Tick+=(_,_)=>Blink();_blinkTimer.Start();BuildEyes();}
 private void Window_Loaded(object sender,RoutedEventArgs e){PositionCompact();RefreshUi();}
 private void PositionCompact(){Left=SystemParameters.WorkArea.Left+(SystemParameters.WorkArea.Width-Width)/2;Top=SystemParameters.WorkArea.Top+2;}
 private void RefreshUi(){var now=DateTime.Now;CompactClock.Text=now.ToString("HH:mm");ClockLarge.Text=now.ToString("HH:mm");DateText.Text=now.ToString("dddd, dd MMMM");var s=_metrics.Read();CpuText.Text=$"CPU  {s.Cpu}";RamText.Text=$"RAM  {s.Ram}";BatteryText.Text=$"Battery  {s.Battery}";}
 private void Window_MouseEnter(object sender,System.Windows.Input.MouseEventArgs e){if(!_expanded)Expand();}
 private void Window_MouseLeave(object sender,System.Windows.Input.MouseEventArgs e){if(_expanded&&!IsMouseOver)Collapse();}
 private void Compact_Click(object sender,System.Windows.Input.MouseButtonEventArgs e){if(e.ClickCount>=2){DragMove();return;}Expand();}
 private void Expand(){_expanded=true;CompactView.Visibility=Visibility.Collapsed;ExpandedView.Visibility=Visibility.Visible;Width=520;Height=360;Left=SystemParameters.WorkArea.Left+(SystemParameters.WorkArea.Width-Width)/2;Top=SystemParameters.WorkArea.Top+2;}
 private void Collapse(){_expanded=false;ExpandedView.Visibility=Visibility.Collapsed;CompactView.Visibility=Visibility.Visible;Width=190;Height=48;PositionCompact();}
 private void Collapse_Click(object sender,RoutedEventArgs e)=>Collapse();
 private void FocusStart_Click(object sender,RoutedEventArgs e)=>_focus.Start(25);
 private void FocusStop_Click(object sender,RoutedEventArgs e)=>_focus.Stop();
 private void Tab_Click(object sender,RoutedEventArgs e){if(sender is Button b&&b.Tag is string tab)StatusText.Text=tab switch{"Settings"=>"Settings editor is next integration milestone.","Clipboard"=>$"Clipboard capture active · {_clipboard.History.Count} text items","Files"=>"File Shelf drag/drop integration is in progress.","Tools"=>"Timers, notes and utilities are being added module by module.",_=>"LxH Notch · Home dashboard"};}
 private void BuildEyes(){EyesPanel.Children.Clear();if(!_settings.EyesEnabled)return;for(int i=0;i<2;i++){var eye=new Border{Width=_settings.EyeWidth,Height=_settings.EyeHeight,CornerRadius=new CornerRadius(8),Background=Accent(),Margin=new Thickness(i==0?0:_settings.EyeSpacing,0,0,0),Effect=_settings.EyeGlow?new System.Windows.Media.Effects.DropShadowEffect{Color=((SolidColorBrush)Accent()).Color,BlurRadius=12,ShadowDepth=0,Opacity=.85}:null};EyesPanel.Children.Add(eye);}}
 private Brush Accent(){try{return new SolidColorBrush((Color)ColorConverter.ConvertFromString(_settings.AccentHex));}catch{return Brushes.LightBlue;}}
 private void Blink(){if(!_settings.EyesEnabled||EyesPanel.Children.Count!=2)return;foreach(Border eye in EyesPanel.Children){var a=new DoubleAnimation(_settings.EyeHeight,2,TimeSpan.FromMilliseconds(95)){AutoReverse=true};eye.BeginAnimation(HeightProperty,a);}}
 protected override void OnClosed(EventArgs e){_uiTimer.Stop();_blinkTimer.Stop();_clipboard.Dispose();base.OnClosed(e);}
}
