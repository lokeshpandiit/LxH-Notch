using System.Diagnostics;
using System.Runtime.InteropServices;
namespace LxH.Notch.Services;
public sealed class SystemMetricsService
{
 private readonly PerformanceCounter? _cpu; private readonly PerformanceCounter? _ram;
 [StructLayout(LayoutKind.Sequential)] private struct SYSTEM_POWER_STATUS{public byte ACLineStatus;public byte BatteryFlag;public byte BatteryLifePercent;public byte Reserved1;public int BatteryLifeTime;public int BatteryFullLifeTime;}
 [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
 public SystemMetricsService(){try{_cpu=new PerformanceCounter("Processor","% Processor Time","_Total");_cpu.NextValue();}catch{}try{_ram=new PerformanceCounter("Memory","% Committed Bytes In Use");}catch{}}
 public (string Cpu,string Ram,string Battery) Read(){string cpu="—",ram="—",battery="—";try{if(_cpu!=null)cpu=$"{_cpu.NextValue():0}%";}catch{}try{if(_ram!=null)ram=$"{_ram.NextValue():0}%";}catch{}try{if(GetSystemPowerStatus(out var p)&&p.BatteryLifePercent<=100)battery=$"{p.BatteryLifePercent}%";}catch{}return(cpu,ram,battery);}
}
