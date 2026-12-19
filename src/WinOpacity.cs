using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Permissions;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("WinOpacity")]
[assembly: AssemblyDescription("按窗口设置半透明，全屏时自动恢复不透明")]
[assembly: CompilationRelaxations(8)]
[assembly: RuntimeCompatibility(WrapNonExceptionThrows = true)]
[assembly: AssemblyProduct("WinOpacity")]
[assembly: AssemblyFileVersion("1.14.6.0")]
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
[assembly: AssemblyVersion("1.14.6.0")]
[module: UnverifiableCode]
namespace WinOpacity;

internal static class Program
{
	internal static TrayApp App;

	private static int _firstChanceLogged;

	[STAThread]
	internal static int Main(string[] args)
	{
		try
		{
			Log.Init();
			if (args.Length > 0 && args[0].StartsWith("--", StringComparison.Ordinal))
			{
				string text = BuildCommand(args);
				if (text == null)
				{
					Log.Write("未知命令: " + string.Join(" ", args));
					return 2;
				}
				IntPtr intPtr = Native.FindWindow(null, "WinOpacity_Hidden");
				if (intPtr == IntPtr.Zero)
				{
					Log.Write("命令失败：WinOpacity 主程序未运行。命令=" + text);
					return 3;
				}
				bool flag = Native.SendCommand(intPtr, text);
				Log.Write("发送命令 " + text + " -> " + (flag ? "成功" : "失败"));
				return (!flag) ? 4 : 0;
			}
			bool flag2 = false;
			Process[] processesByName = Process.GetProcessesByName("WinOpacity");
			foreach (Process process in processesByName)
			{
				if (process.Id != Process.GetCurrentProcess().Id)
				{
					flag2 = true;
					break;
				}
			}
			if (flag2)
			{
				IntPtr intPtr2 = Native.FindWindow(null, "WinOpacity_Hidden");
				if (intPtr2 != IntPtr.Zero)
				{
					Native.SendCommand(intPtr2, "show");
				}
				return 0;
			}
			bool createdNew;
			using (Mutex obj = new Mutex(initiallyOwned: true, "Local\\WinOpacity_SingleInstance_1_4", out createdNew))
			{
				if (!createdNew)
				{
					IntPtr intPtr3 = Native.FindWindow(null, "WinOpacity_Hidden");
					if (intPtr3 != IntPtr.Zero)
					{
						Native.SendCommand(intPtr3, "show");
					}
					return 0;
				}
				Application.EnableVisualStyles();
				Application.SetCompatibleTextRenderingDefault(defaultValue: false);
				Application.ThreadException += OnThreadException;
				AppDomain.CurrentDomain.UnhandledException += OnDomainException;
				AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
				AppDomain.CurrentDomain.FirstChanceException += OnFirstChanceException;
				Settings.ImportLegacy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinOpacity"), Settings.Dir);
				App = new TrayApp();
				Application.Run(App);
				GC.KeepAlive(obj);
			}
			return 0;
		}
		catch (Exception ex)
		{
			Log.Write("致命错误: " + ex);
			return 1;
		}
	}

	private static void OnFirstChanceException(object sender, FirstChanceExceptionEventArgs e)
	{
		try
		{
			if (_firstChanceLogged < 40)
			{
				_firstChanceLogged++;
				Exception exception = e.Exception;
				string text = (exception.StackTrace ?? "").Replace("\r", " ").Replace("\n", " | ");
				if (text.Length > 400)
				{
					text = text.Substring(0, 400);
				}
				Log.Write("首次机会异常#" + _firstChanceLogged + ": " + exception.GetType().FullName + ": " + exception.Message + " @ " + text);
			}
		}
		catch
		{
		}
	}

	private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
	{
		Log.Write("UI 线程异常: " + e.Exception);
		try
		{
			if (App != null)
			{
				App.EmergencyRestore();
			}
		}
		catch
		{
		}
	}

	private static void OnDomainException(object sender, UnhandledExceptionEventArgs e)
	{
		Log.Write("未处理异常: " + e.ExceptionObject);
		try
		{
			if (App != null)
			{
				App.EmergencyRestore();
			}
		}
		catch
		{
		}
	}

	private static void OnProcessExit(object sender, EventArgs e)
	{
		try
		{
			if (App != null)
			{
				App.EmergencyRestore();
			}
		}
		catch
		{
		}
	}

	private static string BuildCommand(string[] args)
	{
		string text = args[0].ToLowerInvariant();
		if (text == "--apply" && args.Length >= 3)
		{
			if (!TryParseHwnd(args[1], out var hwnd))
			{
				return null;
			}
			if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				return null;
			}
			return "apply " + hwnd + " " + result;
		}
		if (text == "--reset" && args.Length >= 2)
		{
			if (!TryParseHwnd(args[1], out var hwnd2))
			{
				return null;
			}
			return "reset " + hwnd2;
		}
		switch (text)
		{
		case "--resetall":
			return "resetall";
		case "--status":
			return "status";
		case "--smart":
			if (args.Length >= 3)
			{
				if (!TryParseHwnd(args[1], out var hwnd3))
				{
					return null;
				}
				string text2 = args[2].ToLowerInvariant();
				if (text2 != "on" && text2 != "off")
				{
					return null;
				}
				return "smart " + hwnd3 + " " + text2;
			}
			break;
		}
		if (text == "--smartbg" && args.Length >= 2)
		{
			if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
			{
				return null;
			}
			return "smartbg " + result2;
		}
		if (text == "--bg" && args.Length >= 3)
		{
			if (!TryParseHwnd(args[1], out var hwnd4))
			{
				return null;
			}
			if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result3))
			{
				return null;
			}
			return "bg " + hwnd4 + " " + result3;
		}
		if (text == "--show")
		{
			return "show";
		}
		if (text == "--quit")
		{
			return "quit";
		}
		return null;
	}

	private static bool TryParseHwnd(string text, out long hwnd)
	{
		hwnd = 0L;
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		text = text.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return long.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hwnd);
		}
		return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out hwnd);
	}
}
internal static class Log
{
	private static readonly object Sync = new object();

	private static string _path;

	internal static void Init()
	{
		try
		{
			_path = Path.Combine(Settings.Dir, "app.log");
			if (File.Exists(_path))
			{
				FileInfo fileInfo = new FileInfo(_path);
				if (fileInfo.Length > 1048576)
				{
					File.Delete(_path);
				}
			}
		}
		catch
		{
		}
	}

	internal static void Write(string message)
	{
		try
		{
			lock (Sync)
			{
				if (_path != null)
				{
					File.AppendAllText(_path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine, Encoding.UTF8);
				}
			}
		}
		catch
		{
		}
	}
}
internal static class Settings
{
	internal static bool DefaultSmart;

	internal static bool LegacyBackgroundColumn;

	internal static string Dir
	{
		get
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinOpacity-1.14");
			Directory.CreateDirectory(text);
			return text;
		}
	}

	internal static string FilePath => Path.Combine(Dir, "settings.ini");

	internal static string TargetsPath => Path.Combine(Dir, "targets.dat");

	internal static string RulesPath => Path.Combine(Dir, "rules.dat");

	internal static void ImportLegacy(string source, string destination)
	{
		string path = Path.Combine(destination, "import.done");
		if (File.Exists(path))
		{
			return;
		}
		Directory.CreateDirectory(destination);
		string text = Path.Combine(destination, "importing");
		if (Directory.Exists(text))
		{
			Directory.Delete(text, recursive: true);
		}
		Directory.CreateDirectory(text);
		string[] array = new string[2] { "settings.ini", "rules.dat" };
		string[] array2 = array;
		foreach (string text2 in array2)
		{
			string path2 = Path.Combine(source, text2);
			string text3 = Path.Combine(text, text2);
			if (File.Exists(path2))
			{
				byte[] array3 = File.ReadAllBytes(path2);
				File.WriteAllBytes(text3, array3);
				if (new FileInfo(text3).Length != array3.Length)
				{
					throw new IOException("Legacy import verification failed: " + text2);
				}
			}
		}
		string[] array4 = array;
		foreach (string path3 in array4)
		{
			string text4 = Path.Combine(text, path3);
			string text5 = Path.Combine(destination, path3);
			if (File.Exists(text4) && !File.Exists(text5))
			{
				string text6 = text5 + ".importing";
				if (File.Exists(text6))
				{
					File.Delete(text6);
				}
				File.Copy(text4, text6);
				File.Move(text6, text5);
			}
		}
		Directory.Delete(text, recursive: true);
		File.WriteAllText(path, "1.14.0");
	}

	internal static void Load(out int alpha, out bool autoFullscreen, out bool remember, out int smartBg)
	{
		alpha = 90;
		autoFullscreen = true;
		remember = true;
		smartBg = 20;
		DefaultSmart = false;
		LegacyBackgroundColumn = false;
		bool flag = false;
		bool defaultSmart = false;
		try
		{
			if (!File.Exists(FilePath))
			{
				return;
			}
			string[] array = File.ReadAllLines(FilePath);
			foreach (string text in array)
			{
				int num = text.IndexOf('=');
				if (num <= 0)
				{
					continue;
				}
				string text2 = text.Substring(0, num).Trim();
				string text3 = text.Substring(num + 1).Trim();
				switch (text2)
				{
				case "Alpha":
				{
					if (int.TryParse(text3, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
					{
						alpha = Math.Max(10, Math.Min(95, result2));
					}
					break;
				}
				case "AutoFullscreen":
					autoFullscreen = text3 != "0";
					break;
				case "Remember":
					remember = text3 != "0";
					break;
				case "SmartBg":
				{
					if (int.TryParse(text3, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
					{
						smartBg = Math.Max(1, Math.Min(90, result));
					}
					break;
				}
				case "DefaultSmart":
					flag = true;
					DefaultSmart = text3 != "0";
					break;
				case "SmartDefault":
					defaultSmart = text3 == "1";
					break;
				case "BgAlphaMode":
					LegacyBackgroundColumn = text3 == "1";
					break;
				}
			}
			if (!flag)
			{
				DefaultSmart = defaultSmart;
			}
		}
		catch
		{
		}
	}

	internal static void Save(int alpha, bool autoFullscreen, bool remember, int smartBg)
	{
		try
		{
			File.WriteAllText(FilePath, "Alpha=" + alpha + Environment.NewLine + "AutoFullscreen=" + (autoFullscreen ? "1" : "0") + Environment.NewLine + "Remember=" + (remember ? "1" : "0") + Environment.NewLine + "SmartBg=" + smartBg + Environment.NewLine + (LegacyBackgroundColumn ? ("BgAlphaMode=1" + Environment.NewLine) : "") + "DefaultSmart=" + (DefaultSmart ? "1" : "0") + Environment.NewLine, Encoding.UTF8);
		}
		catch
		{
		}
	}
}
internal sealed class Target
{
	internal IntPtr Hwnd;

	internal int Pid;

	internal int Alpha;

	internal int Bg;

	internal string Title = "";

	internal bool Suspended;

	internal bool OrigCaptured;

	internal bool OrigLayered;

	internal uint OrigColorKey;

	internal byte OrigAlpha;

	internal uint OrigFlags;

	internal IntPtr OrigExStyle;

	internal string RuleKey = "";

	internal bool ExternalOpacity;

	internal bool Smart;

	internal SmartOverlay Overlay;

	internal long LastSmartTick;

	internal int PendingId;

	internal bool HasLayer;

	internal bool Moving;

	internal bool MinimizedHide;

	internal bool CaptureFailed;

	internal int Failures;

	internal int MoveTick;

	internal byte[] Buffer;

	internal int SmartHash;

	internal int SmartStill;

	internal long LastActivityTick;
}
internal sealed class WindowRule
{
	internal string Exe = "";

	internal string ClassName = "";

	internal string Title = "";

	internal int Alpha = 90;

	internal int Bg = 20;

	internal int Slots = 1;

	internal bool Smart;

	internal string Key => BuildKey(Exe, ClassName);

	internal static string BuildKey(string exe, string className)
	{
		return (exe ?? "").ToLowerInvariant() + "\u0001" + (className ?? "").ToLowerInvariant();
	}
}
internal sealed class TrayApp : ApplicationContext
{
	private class Frame
	{
		internal IntPtr Window;

		internal int Id;

		internal int Pid;

		internal int Bg;

		internal int Hash;

		internal LayerBounds Bounds;

		internal bool Player;

		internal bool Ok;

		internal byte[] Pixels;
	}

	private struct InputTime
	{
		internal uint Size;

		internal uint Tick;
	}

	private const int HK_APPLY = 1;

	private const int HK_RESET = 2;

	private const int HK_RESET_ALL = 3;

	private const int HK_OPACITY_UP = 4;

	private const int HK_OPACITY_DOWN = 5;

	private const uint MOD_ALT = 1u;

	private const uint MOD_CONTROL = 2u;

	private const uint MOD_SHIFT = 4u;

	private const uint MOD_NOREPEAT = 16384u;

	private const uint VK_T = 84u;

	private const uint VK_R = 82u;

	private const uint VK_UP = 38u;

	private const uint VK_DOWN = 40u;

	private const int HK_NORMAL = 6;

	private const int HK_LAYERED = 7;

	private readonly Dictionary<IntPtr, Target> _targets = new Dictionary<IntPtr, Target>();

	private readonly object _sync = new object();

	private NotifyIcon _tray;

	private ContextMenuStrip _menu;

	private System.Windows.Forms.Timer _timer;

	private MessageWindow _msg;

	private Icon _icon;

	private int _alpha = 70;

	private bool _autoFullscreen = true;

	private bool _remember = true;

	private int _smartBg = 5;

	private bool _pendingRuleSave;

	private bool _pendingTargetSave;

	private IntPtr _lastForeground = IntPtr.Zero;

	private bool _hotkeyApplyOk;

	private bool _hotkeyResetOk;

	private bool _hotkeyResetAllOk;

	private bool _hotkeyOpacityUpOk;

	private bool _hotkeyOpacityDownOk;

	private bool _accessDeniedNotified;

	private readonly Dictionary<string, WindowRule> _rules = new Dictionary<string, WindowRule>();

	private readonly HashSet<string> _ruleClasses = new HashSet<string>();

	private readonly int _myPid = Process.GetCurrentProcess().Id;

	private Native.EnumWindowsProc _enumProc;

	private int _tickCount;

	private bool _normalKey;

	private bool _layeredKey;

	private readonly Queue<Frame> _requests = new Queue<Frame>();

	private readonly Queue<Frame> _ready = new Queue<Frame>();

	private readonly object _frames = new object();

	private System.Windows.Forms.Timer _smartTimer;

	private IntPtr _location;

	private IntPtr _moving;

	private IntPtr _foreground;

	private Native.WinEventProc _events;

	private bool _stop;

	private int _serial;

	internal TrayApp()
	{
		Settings.Load(out _alpha, out _autoFullscreen, out _remember, out _smartBg);
		_icon = CreateIcon();
		_msg = new MessageWindow();
		_msg.CreateHandleEx();
		_msg.Hotkey += OnHotkey;
		_msg.Command += OnCommand;
		StartSmartWorker();
		_msg.SmartReady += DrainSmartResults;
		RegisterHotkeys();
		RecoverTargets();
		LoadRules();
		_menu = new ContextMenuStrip();
		ContextMenuStrip menu = _menu;
		CancelEventHandler value = delegate(object s, CancelEventArgs e)
		{
			RebuildMenu();
			e.Cancel = false;
		};
		menu.Opening += value;
		_tray = new NotifyIcon();
		_tray.Icon = _icon;
		_tray.Text = "WinOpacity";
		_tray.ContextMenuStrip = _menu;
		_tray.Visible = true;
		_tray.DoubleClick += delegate
		{
			ApplyForeground();
		};
		_tray.BalloonTipClicked += delegate
		{
		};
		_timer = new System.Windows.Forms.Timer();
		_timer.Interval = 250;
		_timer.Tick += delegate
		{
			OnTimerTick();
		};
		_timer.Start();
		_smartTimer = new System.Windows.Forms.Timer();
		_smartTimer.Interval = 16;
		_smartTimer.Tick += delegate
		{
			OnSmartTimerTick();
		};
		_smartTimer.Start();
		SystemEvents.SessionEnding += OnSessionEnding;
		UpdateTrayText();
		Log.Write("WinOpacity 1.14.6 启动完成：普通 " + _alpha + "% / 分层 " + _smartBg + "%");
		if (!_hotkeyApplyOk || !_hotkeyResetOk || !_hotkeyOpacityUpOk || !_hotkeyOpacityDownOk || !_normalKey || !_layeredKey)
		{
			ShowBalloon("部分快捷键注册失败（可能被其他软件占用），可用托盘菜单操作。", ToolTipIcon.Warning);
		}
	}

	private void RegisterHotkeys()
	{
		RegisterModeKeys();
		_hotkeyApplyOk = Native.RegisterHotKey(_msg.Handle, 1, 16387u, 84u);
		_hotkeyResetOk = Native.RegisterHotKey(_msg.Handle, 2, 16387u, 82u);
		_hotkeyResetAllOk = Native.RegisterHotKey(_msg.Handle, 3, 16391u, 82u);
		_hotkeyOpacityUpOk = Native.RegisterHotKey(_msg.Handle, 4, 16387u, 38u);
		_hotkeyOpacityDownOk = Native.RegisterHotKey(_msg.Handle, 5, 16387u, 40u);
	}

	private void UnregisterHotkeys()
	{
		UnregisterModeKeys();
		if (_hotkeyApplyOk)
		{
			Native.UnregisterHotKey(_msg.Handle, 1);
		}
		if (_hotkeyResetOk)
		{
			Native.UnregisterHotKey(_msg.Handle, 2);
		}
		if (_hotkeyResetAllOk)
		{
			Native.UnregisterHotKey(_msg.Handle, 3);
		}
		if (_hotkeyOpacityUpOk)
		{
			Native.UnregisterHotKey(_msg.Handle, 4);
		}
		if (_hotkeyOpacityDownOk)
		{
			Native.UnregisterHotKey(_msg.Handle, 5);
		}
	}

	private void OnHotkey(int id)
	{
		switch (id)
		{
		case 6:
		case 7:
			ApplyForeground(id == 7);
			break;
		case 1:
			ApplyForeground();
			break;
		case 2:
			ResetForeground();
			break;
		case 3:
			ConfirmResetAll();
			break;
		case 4:
			AdjustForegroundAlpha(5);
			break;
		case 5:
			AdjustForegroundAlpha(-5);
			break;
		}
	}

	private void OnCommand(string text)
	{
		try
		{
			string[] array = text.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length == 0)
			{
				return;
			}
			string text2 = array[0].ToLowerInvariant();
			if (text2 == "apply" && array.Length >= 3)
			{
				if (long.TryParse(array[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && int.TryParse(array[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
				{
					Target target = ApplyTo(new IntPtr(result), remember: true, false, result2, null);
					Log.Write("命令 apply hwnd=" + result + " alpha=" + result2 + " -> " + ((target != null) ? "成功" : "失败"));
				}
				return;
			}
			if (text2 == "reset" && array.Length >= 2)
			{
				if (long.TryParse(array[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result3))
				{
					if (_targets.TryGetValue(new IntPtr(result3), out var value))
					{
						ResetTarget(value);
					}
					Log.Write("命令 reset hwnd=" + result3);
				}
				return;
			}
			switch (text2)
			{
			case "resetall":
			{
				int count = _targets.Count;
				RestoreAllTargets();
				Log.Write("命令 resetall，恢复 " + count + " 个窗口");
				break;
			}
			case "status":
				DumpStatus();
				break;
			case "smart":
				if (array.Length >= 3)
				{
					if (!long.TryParse(array[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result4))
					{
						break;
					}
					if (_targets.TryGetValue(new IntPtr(result4), out var value2))
					{
						bool flag = array[2] == "on";
						if (value2.Smart != flag)
						{
							EditTarget(value2, flag, null);
						}
						Log.Write("命令 smart hwnd=" + result4 + " " + array[2] + " -> " + value2.Smart);
					}
					else
					{
						Log.Write("命令 smart：该窗口未应用透明 hwnd=" + result4);
					}
					break;
				}
				goto default;
			default:
				if (text2 == "smartbg" && array.Length >= 2)
				{
					if (int.TryParse(array[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result5))
					{
						SetDefaultBg(result5);
					}
				}
				else if (text2 == "bg" && array.Length >= 3)
				{
					if (long.TryParse(array[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result6) && int.TryParse(array[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result7) && _targets.TryGetValue(new IntPtr(result6), out var value3) && value3.Smart)
					{
						SetTargetAlpha(value3, result7);
						Log.Write("命令 bg hwnd=" + result6 + " -> " + value3.Bg);
					}
				}
				else if (text2 == "show")
				{
					ShowBalloon("WinOpacity 正在运行：" + _targets.Count + " 个窗口透明。", ToolTipIcon.Info);
				}
				else if (text2 == "quit")
				{
					Log.Write("命令 quit，退出");
					ExitApp();
				}
				break;
			}
		}
		catch (Exception ex)
		{
			Log.Write("处理命令出错: " + ex);
		}
	}

	private void DumpStatus()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("status: defaultNormal=" + _alpha + " defaultBg=" + _smartBg + " defaultSmart=" + Settings.DefaultSmart + " autoFullscreen=" + _autoFullscreen + " remember=" + _remember + " targets=" + _targets.Count + " rules=" + _rules.Count);
		foreach (WindowRule value in _rules.Values)
		{
			stringBuilder.AppendLine(string.Format(CultureInfo.InvariantCulture, "rule exe={0} cls={1} alpha={2} bg={3} slots={4} smart={5} title={6}", value.Exe, value.ClassName, value.Alpha, value.Bg, value.Slots, value.Smart, value.Title));
		}
		foreach (Target value2 in _targets.Values)
		{
			stringBuilder.AppendLine(string.Format(CultureInfo.InvariantCulture, "target hwnd=0x{0:X} pid={1} alpha={2} bg={3} suspended={4} smart={5} layerReady={6} captureFailed={7}", value2.Hwnd.ToInt64(), value2.Pid, value2.Alpha, value2.Bg, value2.Suspended, value2.Smart, value2.HasLayer, value2.CaptureFailed));
		}
		Log.Write(stringBuilder.ToString().TrimEnd());
	}

	private Target ApplyTo(IntPtr hwnd, bool remember, bool? forceSmart)
	{
		return ApplyTo(hwnd, remember, forceSmart, null, null);
	}

	private bool ApplyAlpha(Target t)
	{
		if (!IsLive(t))
		{
			return false;
		}
		byte alpha = Modes.BaseAlpha(t.Smart, t.HasLayer, t.ExternalOpacity, t.Alpha);
		if (t.ExternalOpacity)
		{
			return Native.SetQingYinOpacity(t.Hwnd, alpha);
		}
		IntPtr windowLongPtr = Native.GetWindowLongPtr(t.Hwnd, -20);
		bool flag = (windowLongPtr.ToInt64() & 0x80000) != 0;
		if (!t.OrigCaptured)
		{
			t.OrigExStyle = windowLongPtr;
			t.OrigLayered = flag;
			if (flag)
			{
				if (Native.GetLayeredWindowAttributes(t.Hwnd, out var colorKey, out var alpha2, out var flags))
				{
					t.OrigColorKey = colorKey;
					t.OrigAlpha = alpha2;
					t.OrigFlags = flags;
				}
				else
				{
					t.OrigAlpha = byte.MaxValue;
					t.OrigFlags = 2u;
				}
			}
			t.OrigCaptured = true;
		}
		if (!flag)
		{
			Native.SetWindowLongPtr(t.Hwnd, -20, new IntPtr(windowLongPtr.ToInt64() | 0x80000));
			if ((Native.GetWindowLongPtr(t.Hwnd, -20).ToInt64() & 0x80000) == 0)
			{
				return false;
			}
		}
		if (!Native.SetLayeredWindowAttributes(t.Hwnd, 0u, alpha, 2u))
		{
			return false;
		}
		return true;
	}

	private void Restore(Target t)
	{
		if (!IsLive(t))
		{
			return;
		}
		DisposeSmart(t);
		if (t.ExternalOpacity)
		{
			Native.SetQingYinOpacity(t.Hwnd, byte.MaxValue);
			t.Suspended = true;
			Log.Write("恢复不透明（应用内 API） hwnd=0x" + t.Hwnd.ToInt64().ToString("X") + " title=" + t.Title);
		}
		else if (t.OrigCaptured)
		{
			if (!t.OrigLayered)
			{
				Native.SetWindowLongPtr(value: new IntPtr(Native.GetWindowLongPtr(t.Hwnd, -20).ToInt64() & -524289), hWnd: t.Hwnd, index: -20);
			}
			else if (!Native.SetLayeredWindowAttributes(t.Hwnd, t.OrigColorKey, t.OrigAlpha, t.OrigFlags))
			{
				Native.SetLayeredWindowAttributes(t.Hwnd, 0u, byte.MaxValue, 2u);
			}
			t.Suspended = true;
			Log.Write("恢复不透明 hwnd=0x" + t.Hwnd.ToInt64().ToString("X") + " title=" + t.Title);
		}
	}

	private void ResetTarget(Target t)
	{
		Restore(t);
		DisposeSmart(t);
		_targets.Remove(t.Hwnd);
		string ruleKey = t.RuleKey;
		if (!string.IsNullOrEmpty(ruleKey) && _rules.TryGetValue(ruleKey, out var value))
		{
			int num = CountTargetsForRule(ruleKey);
			if (num <= 0)
			{
				_rules.Remove(ruleKey);
				RebuildRuleClasses();
				Log.Write("恢复不透明并忘记规则 exe=" + value.Exe + " cls=" + value.ClassName);
			}
			else
			{
				value.Slots = Math.Max(1, num);
				Log.Write("恢复不透明，保留记忆，窗口数 -> " + value.Slots + "（" + value.Exe + "）");
			}
			SaveRules();
		}
		SaveTargets();
		UpdateTrayText();
	}

	private void ResetForeground()
	{
		IntPtr intPtr = CurrentForeground();
		if (intPtr != IntPtr.Zero && _targets.TryGetValue(intPtr, out var value))
		{
			ResetTarget(value);
			ShowBalloon("已恢复不透明：" + Shorten(value.Title, 20), ToolTipIcon.None);
		}
		else if (_targets.Count > 0)
		{
			ShowBalloon("当前窗口没有应用透明。可用 Ctrl+Alt+Shift+R 全部恢复。", ToolTipIcon.Info);
		}
	}

	private void ApplyForeground()
	{
		ApplyForeground(null);
	}

	private void ApplyForeground(bool? forceSmart)
	{
		IntPtr intPtr = CurrentForeground();
		if (intPtr == IntPtr.Zero)
		{
			ShowBalloon("请先切换到要设为半透明的窗口，再按 Ctrl+Alt+T。", ToolTipIcon.Info);
			return;
		}
		if (_autoFullscreen && Native.IsFullscreen(intPtr))
		{
			ShowBalloon("当前窗口处于全屏状态，已跳过（全屏时保持不透明，退出全屏后自动恢复透明）。", ToolTipIcon.Info);
			return;
		}
		Target target = ApplyTo(intPtr, remember: true, forceSmart);
		if (target != null)
		{
			ShowBalloon(Shorten(target.Title, 20) + "    " + Modes.Summary(target.Smart, target.Alpha, target.Bg), ToolTipIcon.None);
		}
	}

	private void RestoreAllTargets()
	{
		foreach (Target item in new List<Target>(_targets.Values))
		{
			Restore(item);
			DisposeSmart(item);
		}
		_targets.Clear();
		_rules.Clear();
		_ruleClasses.Clear();
		SaveTargets();
		SaveRules();
		UpdateTrayText();
	}

	private void DisposeSmart(Target t)
	{
		if (t == null)
		{
			return;
		}
		t.PendingId = 0;
		t.HasLayer = false;
		t.Moving = false;
		t.Buffer = null;
		t.SmartHash = 0;
		t.Failures = 0;
		t.CaptureFailed = false;
		if (t.Overlay == null)
		{
			return;
		}
		try
		{
			if (!t.Overlay.IsDisposed)
			{
				t.Overlay.Hide();
				t.Overlay.Dispose();
			}
		}
		catch
		{
		}
		t.Overlay = null;
	}

	private void RememberWindow(Target t)
	{
		if (!_remember)
		{
			return;
		}
		try
		{
			string @class = Native.GetClass(t.Hwnd);
			if (string.IsNullOrEmpty(@class) || @class == "#32770")
			{
				return;
			}
			string text = Native.RuleClass(t.Hwnd, @class);
			string text2 = ResolveExePath(t.Hwnd, t.Pid, @class);
			if (string.IsNullOrEmpty(text2))
			{
				return;
			}
			string text3 = WindowRule.BuildKey(text2, text);
			if (_rules.TryGetValue(text3, out var value))
			{
				bool flag = false;
				if (value.Alpha != t.Alpha)
				{
					value.Alpha = t.Alpha;
					flag = true;
				}
				if (value.Bg != t.Bg)
				{
					value.Bg = t.Bg;
					flag = true;
				}
				if (value.Title != t.Title)
				{
					value.Title = t.Title;
					flag = true;
				}
				if (value.Smart != t.Smart)
				{
					value.Smart = t.Smart;
					flag = true;
				}
				if (flag)
				{
					SaveRules();
				}
			}
			else
			{
				value = new WindowRule();
				value.Exe = text2;
				value.ClassName = text;
				value.Title = t.Title;
				value.Alpha = t.Alpha;
				value.Bg = t.Bg;
				value.Smart = t.Smart;
				_rules[text3] = value;
				_ruleClasses.Add(text.ToLowerInvariant());
				SaveRules();
				Log.Write("记住窗口 exe=" + text2 + " cls=" + text + (t.Smart ? (" 分层 背景层不透明度=" + t.Bg + "%") : (" 整窗透明度=" + t.Alpha + "%")));
			}
			t.RuleKey = text3;
			int num = CountTargetsForRule(text3);
			if (num > value.Slots)
			{
				value.Slots = num;
				SaveRules();
				Log.Write("记住的窗口数量增加 -> " + num + "（" + text2 + "）");
			}
		}
		catch (Exception ex)
		{
			Log.Write("记住窗口失败: " + ex.Message);
		}
	}

	private void ForgetRule(WindowRule rule)
	{
		if (rule == null || !_rules.Remove(rule.Key))
		{
			return;
		}
		foreach (Target value in _targets.Values)
		{
			if (value.RuleKey == rule.Key)
			{
				value.RuleKey = "";
			}
		}
		RebuildRuleClasses();
		SaveRules();
		Log.Write("忘记规则 exe=" + rule.Exe + " cls=" + rule.ClassName);
	}

	private void RebuildRuleClasses()
	{
		_ruleClasses.Clear();
		foreach (WindowRule value in _rules.Values)
		{
			_ruleClasses.Add(value.ClassName.ToLowerInvariant());
		}
	}

	private void LoadRules()
	{
		try
		{
			if (!File.Exists(Settings.RulesPath))
			{
				return;
			}
			string[] array = File.ReadAllLines(Settings.RulesPath);
			foreach (string text in array)
			{
				if (string.IsNullOrWhiteSpace(text))
				{
					continue;
				}
				string[] array2 = text.Split('\t');
				if (array2.Length < 4)
				{
					continue;
				}
				WindowRule windowRule = new WindowRule();
				windowRule.Exe = Unescape(array2[0]);
				windowRule.ClassName = Unescape(array2[1]);
				if (!int.TryParse(array2[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
				{
					continue;
				}
				windowRule.Title = Unescape(array2[3]);
				if (array2.Length >= 5 && int.TryParse(array2[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
				{
					windowRule.Slots = Math.Max(1, Math.Min(9, result2));
				}
				bool flag = array2.Length >= 6 && array2[5] == "1";
				int result3 = _smartBg;
				if (array2.Length < 7 || int.TryParse(array2[6], out result3))
				{
					if (array2.Length == 6 && flag && Settings.LegacyBackgroundColumn)
					{
						result3 = result;
						result = _alpha;
					}
					windowRule.Smart = flag;
					windowRule.Alpha = Modes.Clamp(layered: false, result);
					windowRule.Bg = Modes.Clamp(layered: true, result3);
					if (windowRule.Exe.Length != 0 && windowRule.ClassName.Length != 0)
					{
						_rules[windowRule.Key] = windowRule;
					}
				}
			}
			RebuildRuleClasses();
			Log.Write("已加载 " + _rules.Count + " 条“记住”规则");
		}
		catch (Exception ex)
		{
			Log.Write("加载规则失败: " + ex.Message);
		}
	}

	private void SaveRules()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder();
			foreach (WindowRule value in _rules.Values)
			{
				stringBuilder.AppendLine(Escape(value.Exe) + "\t" + Escape(value.ClassName) + "\t" + value.Alpha.ToString(CultureInfo.InvariantCulture) + "\t" + Escape(value.Title) + "\t" + value.Slots.ToString(CultureInfo.InvariantCulture) + "\t" + (value.Smart ? "1" : "0") + "\t" + value.Bg.ToString(CultureInfo.InvariantCulture));
			}
			File.WriteAllText(Settings.RulesPath, stringBuilder.ToString(), Encoding.UTF8);
		}
		catch
		{
		}
	}

	private static string ResolveExePath(IntPtr hwnd, int pid, string cls)
	{
		string processPath = GetProcessPath(pid);
		if (string.IsNullOrEmpty(processPath))
		{
			return null;
		}
		if (string.Equals(cls, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase) || processPath.EndsWith("applicationframehost.exe", StringComparison.OrdinalIgnoreCase))
		{
			string hostedUwpExe = GetHostedUwpExe(hwnd, pid);
			if (!string.IsNullOrEmpty(hostedUwpExe))
			{
				return hostedUwpExe;
			}
		}
		return processPath;
	}

	private static string GetProcessPath(int pid)
	{
		try
		{
			using Process process = Process.GetProcessById(pid);
			return process.MainModule.FileName;
		}
		catch
		{
			return null;
		}
	}

	private static string GetHostedUwpExe(IntPtr frameHwnd, int hostPid)
	{
		try
		{
			IntPtr window = Native.GetWindow(frameHwnd, 5u);
			int num = 0;
			while (window != IntPtr.Zero && num++ < 32)
			{
				int pid = Native.GetPid(window);
				if (pid != 0 && pid != hostPid)
				{
					string processPath = GetProcessPath(pid);
					if (!string.IsNullOrEmpty(processPath) && !processPath.EndsWith("applicationframehost.exe", StringComparison.OrdinalIgnoreCase))
					{
						return processPath;
					}
				}
				window = Native.GetWindow(window, 2u);
			}
		}
		catch
		{
		}
		return null;
	}

	private int CountTargetsForRule(string key)
	{
		if (string.IsNullOrEmpty(key))
		{
			return 0;
		}
		int num = 0;
		foreach (Target value in _targets.Values)
		{
			if (value.RuleKey == key)
			{
				num++;
			}
		}
		return num;
	}

	private void ScanRememberedWindows()
	{
		if (_remember && _rules.Count != 0)
		{
			if (_enumProc == null)
			{
				_enumProc = ScanOneWindow;
			}
			Native.EnumWindows(_enumProc, IntPtr.Zero);
		}
	}

	private bool ScanOneWindow(IntPtr hwnd, IntPtr lparam)
	{
		try
		{
			if (!Native.IsWindowVisible(hwnd))
			{
				return true;
			}
			if (hwnd == _msg.Handle)
			{
				return true;
			}
			if (_targets.ContainsKey(hwnd))
			{
				return true;
			}
			if (Native.IsShellWindow(hwnd))
			{
				return true;
			}
			string @class = Native.GetClass(hwnd);
			if (string.IsNullOrEmpty(@class))
			{
				return true;
			}
			string text = Native.RuleClass(hwnd, @class);
			if (!_ruleClasses.Contains(text.ToLowerInvariant()))
			{
				return true;
			}
			string title = Native.GetTitle(hwnd);
			if (title.Length == 0)
			{
				return true;
			}
			if (_autoFullscreen && Native.IsFullscreen(hwnd))
			{
				return true;
			}
			if (Native.GetWindow(hwnd, 4u) != IntPtr.Zero || Native.IsCloaked(hwnd) || Native.IsIconic(hwnd))
			{
				return true;
			}
			int pid = Native.GetPid(hwnd);
			if (pid == 0 || pid == _myPid)
			{
				return true;
			}
			string text2 = ResolveExePath(hwnd, pid, @class);
			if (string.IsNullOrEmpty(text2))
			{
				return true;
			}
			if (!_rules.TryGetValue(WindowRule.BuildKey(text2, text), out var value))
			{
				return true;
			}
			if (CountTargetsForRule(value.Key) >= value.Slots)
			{
				return true;
			}
			Target target = ApplyTo(hwnd, remember: false, value.Smart, value.Alpha, value.Bg);
			if (target != null)
			{
				target.RuleKey = value.Key;
				Log.Write("记忆恢复 hwnd=0x" + hwnd.ToInt64().ToString("X") + " exe=" + text2 + (value.Smart ? (" 分层 背景层不透明度=" + value.Bg + "%") : (" 整窗透明度=" + value.Alpha + "%")) + " title=" + title);
			}
		}
		catch (Exception ex)
		{
			Log.Write("扫描窗口失败: " + ex.Message);
		}
		return true;
	}

	private static string Escape(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		return s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r")
			.Replace("\n", "\\n");
	}

	private static string Unescape(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			if (c == '\\' && i + 1 < s.Length)
			{
				i++;
				char c2 = s[i];
				switch (c2)
				{
				case 't':
					stringBuilder.Append('\t');
					break;
				case 'r':
					stringBuilder.Append('\r');
					break;
				case 'n':
					stringBuilder.Append('\n');
					break;
				case '\\':
					stringBuilder.Append('\\');
					break;
				default:
					stringBuilder.Append(c2);
					break;
				}
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	internal void EmergencyRestore()
	{
		try
		{
			lock (_sync)
			{
				foreach (Target item in new List<Target>(_targets.Values))
				{
					Restore(item);
					DisposeSmart(item);
				}
				_targets.Clear();
				SaveTargets();
			}
		}
		catch
		{
		}
	}

	private void OnTimerTick()
	{
		if (_pendingRuleSave)
		{
			_pendingRuleSave = false;
			SaveRules();
		}
		if (_pendingTargetSave)
		{
			_pendingTargetSave = false;
			SaveTargets();
		}
		IntPtr foregroundWindow = Native.GetForegroundWindow();
		if (IsSelectable(foregroundWindow))
		{
			_lastForeground = foregroundWindow;
		}
		List<IntPtr> list = null;
		foreach (Target item in new List<Target>(_targets.Values))
		{
			if (!IsLive(item))
			{
				if (list == null)
				{
					list = new List<IntPtr>();
				}
				list.Add(item.Hwnd);
				continue;
			}
			string title = Native.GetTitle(item.Hwnd);
			if (!string.IsNullOrEmpty(title) && title != item.Title)
			{
				item.Title = title;
			}
			SyncFullscreen(item, _autoFullscreen, Native.IsFullscreen(item.Hwnd));
			if (!item.Suspended && !item.ExternalOpacity && (Native.GetWindowLongPtr(item.Hwnd, -20).ToInt64() & 0x80000) == 0)
			{
				ApplyAlpha(item);
			}
		}
		if (list != null)
		{
			foreach (IntPtr item2 in list)
			{
				if (_targets.TryGetValue(item2, out var value))
				{
					_targets.Remove(item2);
					DisposeSmart(value);
					Log.Write("窗口已关闭，移除 hwnd=0x" + item2.ToInt64().ToString("X"));
				}
			}
			SaveTargets();
			UpdateTrayText();
		}
		_tickCount++;
		if (_tickCount % 3 == 1)
		{
			ScanRememberedWindows();
		}
	}

	private void OnSessionEnding(object sender, SessionEndingEventArgs e)
	{
		EmergencyRestore();
	}

	private void SetDefaultAlpha(int alpha)
	{
		if (alpha < 10)
		{
			alpha = 10;
		}
		if (alpha > 95)
		{
			alpha = 95;
		}
		_alpha = alpha;
		Settings.Save(_alpha, _autoFullscreen, _remember, _smartBg);
		UpdateTrayText();
		Log.Write("默认整窗透明度 = " + alpha + "%（只影响新应用的窗口）");
	}

	private void SetDefaultBg(int bg)
	{
		if (bg < 1)
		{
			bg = 1;
		}
		if (bg > 90)
		{
			bg = 90;
		}
		_smartBg = bg;
		Settings.Save(_alpha, _autoFullscreen, _remember, _smartBg);
		UpdateTrayText();
		Log.Write("默认背景层不透明度 = " + bg + "%（只影响新应用的窗口）");
	}

	private void SetDefaultSmart(bool smart)
	{
		Settings.DefaultSmart = smart;
		Settings.Save(_alpha, _autoFullscreen, _remember, _smartBg);
		Log.Write("新窗口默认透明模式 = " + (smart ? "分层（抠图）" : "整窗"));
	}

	internal void SyncFullscreen(Target t, bool enabled, bool fullscreen)
	{
		if (enabled && fullscreen)
		{
			if (!t.Suspended)
			{
				Restore(t);
			}
		}
		else if (t.Suspended && ApplyAlpha(t))
		{
			t.Suspended = false;
			if (t.Smart)
			{
				Wake(t);
			}
		}
	}

	private void SetAutoFullscreen(bool enabled)
	{
		if (_autoFullscreen == enabled)
		{
			return;
		}
		_autoFullscreen = enabled;
		Settings.Save(_alpha, _autoFullscreen, _remember, _smartBg);
		foreach (Target item in new List<Target>(_targets.Values))
		{
			if (IsLive(item))
			{
				SyncFullscreen(item, enabled, Native.IsFullscreen(item.Hwnd));
			}
		}
		Log.Write("全屏时暂停透明=" + _autoFullscreen);
	}

	private void AdjustForegroundAlpha(int delta)
	{
		IntPtr intPtr = CurrentForeground();
		if (intPtr == IntPtr.Zero || !_targets.TryGetValue(intPtr, out var value))
		{
			ShowBalloon("当前窗口还没有应用透明，先按 Ctrl+Alt+T。", ToolTipIcon.Info);
			return;
		}
		int num = (value.Smart ? value.Bg : value.Alpha);
		int num2 = (value.Smart ? 1 : 10);
		int num3 = (value.Smart ? 90 : 95);
		int num4 = num + delta;
		if (num4 < num2)
		{
			num4 = num2;
		}
		if (num4 > num3)
		{
			num4 = num3;
		}
		if (num4 != num)
		{
			SetTargetAlpha(value, num4);
		}
	}

	private void ToggleRemember()
	{
		_remember = !_remember;
		Settings.Save(_alpha, _autoFullscreen, _remember, _smartBg);
		UpdateTrayText();
		Log.Write("记住窗口 = " + _remember);
	}

	private void SetRuleSlots(WindowRule rule, int slots)
	{
		if (rule != null)
		{
			rule.Slots = Math.Max(1, Math.Min(9, slots));
			SaveRules();
			Log.Write("规则同时还原窗口数 = " + rule.Slots + "（" + rule.Exe + "）");
		}
	}

	private void ToggleAutoStart()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
			if (registryKey != null)
			{
				if (IsAutoStartEnabled())
				{
					registryKey.DeleteValue("WinOpacity", throwOnMissingValue: false);
				}
				else
				{
					registryKey.SetValue("WinOpacity", "\"" + Application.ExecutablePath + "\"");
				}
			}
		}
		catch (Exception ex)
		{
			Log.Write("设置开机启动失败: " + ex.Message);
		}
	}

	private static bool IsAutoStartEnabled()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: false);
			if (registryKey == null)
			{
				return false;
			}
			object value = registryKey.GetValue("WinOpacity");
			return value != null && value.ToString().Trim('"').Length > 0;
		}
		catch
		{
			return false;
		}
	}

	private void UpdateTrayText()
	{
		try
		{
			string text = "WinOpacity · " + _targets.Count + " 个窗口透明";
			if (text.Length > 63)
			{
				text = text.Substring(0, 63);
			}
			_tray.Text = text;
		}
		catch
		{
		}
	}

	private void ShowBalloon(string message, ToolTipIcon icon)
	{
		try
		{
			_tray.BalloonTipTitle = "WinOpacity";
			_tray.BalloonTipText = message;
			_tray.BalloonTipIcon = icon;
			_tray.ShowBalloonTip(2500);
		}
		catch
		{
		}
	}

	private void ExitApp()
	{
		_timer.Stop();
		if (_smartTimer != null)
		{
			_smartTimer.Stop();
		}
		StopSmartWorker();
		UnregisterHotkeys();
		if (_pendingRuleSave)
		{
			_pendingRuleSave = false;
			SaveRules();
		}
		if (_pendingTargetSave)
		{
			_pendingTargetSave = false;
			SaveTargets();
		}
		EmergencyRestore();
		_tray.Visible = false;
		_tray.Dispose();
		SystemEvents.SessionEnding -= OnSessionEnding;
		ExitThread();
	}

	private void SaveTargets()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder();
			foreach (Target value in _targets.Values)
			{
				stringBuilder.AppendLine(string.Join("\t", value.Hwnd.ToInt64().ToString(CultureInfo.InvariantCulture), value.Pid.ToString(CultureInfo.InvariantCulture), value.Alpha.ToString(CultureInfo.InvariantCulture), (value.OrigLayered ? 1 : 0).ToString(CultureInfo.InvariantCulture), value.OrigColorKey.ToString(CultureInfo.InvariantCulture), value.OrigAlpha.ToString(CultureInfo.InvariantCulture), value.OrigFlags.ToString(CultureInfo.InvariantCulture), value.OrigExStyle.ToInt64().ToString(CultureInfo.InvariantCulture), value.Smart ? "1" : "0", value.Bg.ToString(CultureInfo.InvariantCulture)));
			}
			File.WriteAllText(Settings.TargetsPath, stringBuilder.ToString(), Encoding.UTF8);
		}
		catch
		{
		}
	}

	private void RecoverTargets()
	{
		try
		{
			if (!File.Exists(Settings.TargetsPath))
			{
				return;
			}
			string[] array = File.ReadAllLines(Settings.TargetsPath);
			int num = 0;
			string[] array2 = array;
			foreach (string text in array2)
			{
				if (string.IsNullOrWhiteSpace(text))
				{
					continue;
				}
				string[] array3 = text.Split('\t');
				if (array3.Length < 8 || !long.TryParse(array3[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) || !long.TryParse(array3[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2) || !long.TryParse(array3[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result3) || !long.TryParse(array3[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result4) || !long.TryParse(array3[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result5) || !long.TryParse(array3[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result6) || !long.TryParse(array3[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result7) || !long.TryParse(array3[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result8))
				{
					continue;
				}
				IntPtr intPtr = new IntPtr(result);
				if (!Native.IsWindow(intPtr) || Native.GetPid(intPtr) != (int)result2)
				{
					continue;
				}
				Target target = new Target();
				target.Hwnd = intPtr;
				target.Pid = (int)result2;
				target.Alpha = (int)result3;
				target.Bg = 20;
				int percent = (int)result3;
				if (array3.Length >= 10)
				{
					if (!long.TryParse(array3[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out var result9))
					{
						continue;
					}
					target.Smart = array3[8] == "1";
					target.Bg = (int)result9;
					percent = (target.Smart ? target.Bg : target.Alpha);
				}
				else if (array3.Length >= 9)
				{
					target.Smart = array3[8] == "1";
					percent = (int)result3;
				}
				target.OrigCaptured = true;
				target.OrigLayered = result4 != 0;
				target.OrigColorKey = (uint)result5;
				target.OrigAlpha = (byte)result6;
				target.OrigFlags = (uint)result7;
				target.OrigExStyle = new IntPtr(result8);
				if ((Native.GetWindowLongPtr(intPtr, -20).ToInt64() & 0x80000) != 0 && Native.GetLayeredWindowAttributes(intPtr, out var _, out var alpha, out var _) && (alpha == AlphaByte(percent) || (target.Smart && (alpha == 1 || alpha == byte.MaxValue || (array3.Length == 9 && alpha == AlphaByte(_smartBg))))))
				{
					Restore(target);
					num++;
				}
			}
			if (num > 0)
			{
				Log.Write("崩溃恢复：恢复了 " + num + " 个窗口");
			}
			File.Delete(Settings.TargetsPath);
		}
		catch (Exception ex)
		{
			Log.Write("崩溃恢复失败: " + ex.Message);
		}
	}

	private static byte AlphaByte(int percent)
	{
		if (percent < 0)
		{
			percent = 0;
		}
		if (percent > 100)
		{
			percent = 100;
		}
		return (byte)Math.Round((double)percent * 255.0 / 100.0);
	}

	private static string Shorten(string text, int max)
	{
		if (string.IsNullOrEmpty(text))
		{
			return "(未命名窗口)";
		}
		if (text.Length <= max)
		{
			return text;
		}
		return text.Substring(0, max - 1) + "…";
	}

	private static Icon CreateIcon()
	{
		Bitmap bitmap = new Bitmap(32, 32);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			graphics.Clear(Color.Transparent);
			using (SolidBrush brush = new SolidBrush(Color.FromArgb(60, 0, 0, 0)))
			{
				graphics.FillRectangle(brush, 6, 8, 23, 19);
			}
			using (SolidBrush brush2 = new SolidBrush(Color.FromArgb(235, 45, 120, 220)))
			{
				graphics.FillRectangle(brush2, 4, 6, 23, 19);
			}
			using (Pen pen = new Pen(Color.FromArgb(255, 255, 255, 255), 2f))
			{
				graphics.DrawRectangle(pen, 4, 6, 23, 19);
			}
			using Font font = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
			StringFormat stringFormat = new StringFormat();
			stringFormat.Alignment = StringAlignment.Center;
			stringFormat.LineAlignment = StringAlignment.Center;
			graphics.DrawString("A", font, Brushes.White, new RectangleF(4f, 5f, 23f, 20f), stringFormat);
		}
		IntPtr hicon = bitmap.GetHicon();
		using Icon icon = Icon.FromHandle(hicon);
		Icon result = (Icon)icon.Clone();
		Native.DestroyIcon(hicon);
		bitmap.Dispose();
		return result;
	}

	private void RegisterModeKeys()
	{
		uint fsModifiers = 16387u;
		_normalKey = Native.RegisterHotKey(_msg.Handle, 6, fsModifiers, 49u);
		_layeredKey = Native.RegisterHotKey(_msg.Handle, 7, fsModifiers, 50u);
	}

	private void UnregisterModeKeys()
	{
		if (_normalKey)
		{
			Native.UnregisterHotKey(_msg.Handle, 6);
		}
		if (_layeredKey)
		{
			Native.UnregisterHotKey(_msg.Handle, 7);
		}
	}

	private static bool IsLive(Target t)
	{
		if (t != null && t.Pid > 0 && Native.IsWindow(t.Hwnd))
		{
			return Native.GetPid(t.Hwnd) == t.Pid;
		}
		return false;
	}

	private bool IsSelectable(IntPtr h)
	{
		if (h == IntPtr.Zero || !Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.IsShellWindow(h) || Native.GetPid(h) == _myPid || Native.IsCloaked(h))
		{
			return false;
		}
		string @class = Native.GetClass(h);
		if (@class != "#32768" && @class != "TopLevelWindowForOverflowXamlIsland")
		{
			return @class != "XamlExplorerHostIslandWindow";
		}
		return false;
	}

	private IntPtr CurrentForeground()
	{
		IntPtr foregroundWindow = Native.GetForegroundWindow();
		if (IsSelectable(foregroundWindow))
		{
			_lastForeground = foregroundWindow;
		}
		if (!IsSelectable(_lastForeground))
		{
			return IntPtr.Zero;
		}
		return _lastForeground;
	}

	private WindowRule Lookup(IntPtr h)
	{
		if (!_remember || _rules.Count == 0)
		{
			return null;
		}
		string @class = Native.GetClass(h);
		string text = Native.RuleClass(h, @class);
		if (!_ruleClasses.Contains(text.ToLowerInvariant()))
		{
			return null;
		}
		string text2 = ResolveExePath(h, Native.GetPid(h), @class);
		if (string.IsNullOrEmpty(text2) || !_rules.TryGetValue(WindowRule.BuildKey(text2, text), out var value))
		{
			return null;
		}
		return value;
	}

	private Target ApplyTo(IntPtr hwnd, bool remember, bool? mode, int? whole, int? bg)
	{
		if (!IsSelectable(hwnd) || (_autoFullscreen && Native.IsFullscreen(hwnd)))
		{
			return null;
		}
		if (_targets.TryGetValue(hwnd, out var value) && !IsLive(value))
		{
			DisposeSmart(value);
			_targets.Remove(hwnd);
			value = null;
		}
		if (value == null)
		{
			Target target = new Target();
			target.Hwnd = hwnd;
			target.Pid = Native.GetPid(hwnd);
			target.Title = Native.GetTitle(hwnd);
			target.ExternalOpacity = Native.IsTingYuPlayer(hwnd);
			target.Alpha = _alpha;
			target.Bg = _smartBg;
			target.Smart = Settings.DefaultSmart;
			value = target;
			Modes.Configure(value, Lookup(hwnd), mode, whole, bg);
			if (!ApplyAlpha(value))
			{
				if (value.OrigCaptured && !value.OrigLayered)
				{
					Restore(value);
				}
				if (remember && !_accessDeniedNotified)
				{
					_accessDeniedNotified = true;
					ShowBalloon("无法修改这个窗口。请检查程序权限或改用支持的窗口。", ToolTipIcon.Warning);
				}
				Log.Write("无法应用透明 hwnd=" + hwnd);
				return null;
			}
			_targets.Add(hwnd, value);
			if (value.Smart)
			{
				Wake(value);
			}
		}
		else if (!Change(value, mode ?? value.Smart, whole ?? value.Alpha, bg ?? value.Bg))
		{
			return null;
		}
		if (remember && _remember)
		{
			RememberWindow(value);
			if (_rules.TryGetValue(value.RuleKey, out var value2))
			{
				Broadcast(value2, value);
			}
		}
		SaveTargets();
		UpdateTrayText();
		return value;
	}

	private bool Change(Target t, bool smart, int whole, int bg)
	{
		if (!IsLive(t))
		{
			return false;
		}
		bool flag = smart != t.Smart;
		bool smart2 = t.Smart;
		int alpha = t.Alpha;
		int bg2 = t.Bg;
		Modes.Configure(t, null, smart, whole, bg);
		if (!t.Suspended && (flag || (!smart && alpha != t.Alpha)) && !ApplyAlpha(t))
		{
			Modes.Configure(t, null, smart2, alpha, bg2);
			return false;
		}
		if (flag && !smart)
		{
			DisposeSmart(t);
		}
		if (smart && !t.Suspended && (flag || bg2 != t.Bg || t.CaptureFailed))
		{
			Wake(t);
		}
		_pendingTargetSave = true;
		return true;
	}

	private void Broadcast(WindowRule rule, Target except)
	{
		foreach (Target item in new List<Target>(_targets.Values))
		{
			if (item != except && item.RuleKey == rule.Key)
			{
				Change(item, rule.Smart, rule.Alpha, rule.Bg);
			}
		}
	}

	private void EditTarget(Target t, bool smart, int? value)
	{
		if (_targets.TryGetValue(t.Hwnd, out var value2) && value2 == t)
		{
			int whole = ((!smart && value.HasValue) ? value.Value : t.Alpha);
			int bg = ((smart && value.HasValue) ? value.Value : t.Bg);
			if (Change(t, smart, whole, bg) && _remember && _rules.TryGetValue(t.RuleKey, out var value3))
			{
				value3.Smart = t.Smart;
				value3.Alpha = t.Alpha;
				value3.Bg = t.Bg;
				_pendingRuleSave = true;
				Broadcast(value3, t);
			}
		}
	}

	private void SetTargetAlpha(Target t, int value)
	{
		EditTarget(t, t.Smart, value);
	}

	private void EditRule(WindowRule rule, bool smart, int? value)
	{
		if (!_rules.TryGetValue(rule.Key, out var value2) || value2 != rule)
		{
			return;
		}
		rule.Smart = smart;
		if (value.HasValue)
		{
			if (smart)
			{
				rule.Bg = Modes.Clamp(layered: true, value.Value);
			}
			else
			{
				rule.Alpha = Modes.Clamp(layered: false, value.Value);
			}
		}
		_pendingRuleSave = true;
		Broadcast(rule, null);
	}

	private static ToolStripMenuItem Choice(string text, Action action, bool selected)
	{
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem(text);
		toolStripMenuItem.Checked = selected;
		toolStripMenuItem.Click += delegate
		{
			action();
		};
		return toolStripMenuItem;
	}

	private static void Editor(ToolStripMenuItem entry, bool smart, int whole, int bg, Action<bool, int?> commit)
	{
		Panel panel = new Panel();
		panel.Width = 258;
		panel.Height = 111;
		panel.BackColor = SystemColors.Menu;
		Panel panel2 = panel;
		RadioButton normal = new RadioButton
		{
			Text = "普通透明",
			Checked = !smart,
			Left = 12,
			Top = 7,
			Width = 110
		};
		RadioButton layer = new RadioButton
		{
			Text = "分层透明",
			Checked = smart,
			Left = 132,
			Top = 7,
			Width = 110
		};
		Label caption = new Label
		{
			Left = 12,
			Top = 41,
			Width = 232,
			Height = 24
		};
		TrackBar slider = new TrackBar
		{
			TickStyle = TickStyle.None,
			SmallChange = 1,
			LargeChange = 5,
			AutoSize = false,
			Left = 5,
			Top = 67,
			Width = 244,
			Height = 34
		};
		panel2.Controls.AddRange(new Control[4] { normal, layer, caption, slider });
		bool updating = false;
		Action refresh = delegate
		{
			updating = true;
			slider.Minimum = (smart ? 1 : 10);
			slider.Maximum = (smart ? 90 : 95);
			slider.Value = (smart ? bg : whole);
			slider.AccessibleName = (smart ? "背景层不透明度" : "整窗不透明度");
			caption.Text = slider.AccessibleName + "    " + slider.Value + "%";
			updating = false;
		};
		refresh();
		normal.CheckedChanged += delegate
		{
			if (normal.Checked && smart)
			{
				smart = false;
				refresh();
				commit(arg1: false, null);
			}
		};
		layer.CheckedChanged += delegate
		{
			if (layer.Checked && !smart)
			{
				smart = true;
				refresh();
				commit(arg1: true, null);
			}
		};
		slider.ValueChanged += delegate
		{
			if (!updating)
			{
				if (smart)
				{
					bg = slider.Value;
				}
				else
				{
					whole = slider.Value;
				}
				caption.Text = slider.AccessibleName + "    " + slider.Value + "%";
				commit(smart, slider.Value);
			}
		};
		float num = Math.Max(1f, (float)SystemFonts.MenuFont.Height / 16f);
		if (num > 1.05f)
		{
			panel2.Scale(new SizeF(num, num));
		}
		entry.DropDownItems.Add(new ToolStripControlHost(panel2)
		{
			AutoSize = false,
			Size = panel2.Size
		});
	}

	private void AddLive(ToolStripMenuItem entry, Target t)
	{
		Editor(entry, t.Smart, t.Alpha, t.Bg, delegate(bool smart, int? value)
		{
			EditTarget(t, smart, value);
		});
		if (t.CaptureFailed)
		{
			entry.DropDownItems.Add(new ToolStripMenuItem("抓取不可用，已显示原窗")
			{
				Enabled = false
			});
		}
		entry.DropDownItems.Add(Choice("恢复不透明并移除", delegate
		{
			if (IsLive(t))
			{
				ResetTarget(t);
			}
		}, selected: false));
	}

	private void RebuildMenu()
	{
		while (_menu.Items.Count > 0)
		{
			_menu.Items[0].Dispose();
		}
		IntPtr h = CurrentForeground();
		int pid = ((!(h == IntPtr.Zero)) ? Native.GetPid(h) : 0);
		string text = ((h == IntPtr.Zero) ? "请先选中窗口" : Shorten(Native.GetTitle(h), 24).Replace("&", "&&"));
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("当前  ·  " + text);
		toolStripMenuItem.Enabled = h != IntPtr.Zero;
		ToolStripMenuItem toolStripMenuItem2 = toolStripMenuItem;
		if (_targets.TryGetValue(h, out var value2))
		{
			AddLive(toolStripMenuItem2, value2);
		}
		else if (h != IntPtr.Zero)
		{
			WindowRule windowRule = Lookup(h);
			Action<bool> apply = delegate(bool smart)
			{
				if (IsSelectable(h) && Native.GetPid(h) == pid)
				{
					if (_autoFullscreen && Native.IsFullscreen(h))
					{
						ShowBalloon("请先退出全屏。", ToolTipIcon.Info);
					}
					else
					{
						ApplyTo(h, remember: true, smart);
					}
				}
			};
			toolStripMenuItem2.DropDownItems.Add(Choice("普通透明\tCtrl+Alt+1", delegate
			{
				apply(obj: false);
			}, windowRule != null && !windowRule.Smart));
			toolStripMenuItem2.DropDownItems.Add(Choice("分层透明\tCtrl+Alt+2", delegate
			{
				apply(obj: true);
			}, windowRule?.Smart ?? false));
		}
		_menu.Items.Add(toolStripMenuItem2);
		ToolStripMenuItem toolStripMenuItem3 = new ToolStripMenuItem("已应用窗口  ·  " + _targets.Count);
		toolStripMenuItem3.Enabled = _targets.Count > 0;
		ToolStripMenuItem toolStripMenuItem4 = toolStripMenuItem3;
		foreach (Target item in new List<Target>(_targets.Values))
		{
			string text2 = (item.Suspended ? "全屏暂停" : (item.CaptureFailed ? "抓取不可用" : Modes.Summary(item.Smart, item.Alpha, item.Bg)));
			ToolStripMenuItem toolStripMenuItem5 = new ToolStripMenuItem(Shorten(item.Title, 22).Replace("&", "&&") + "    " + text2);
			AddLive(toolStripMenuItem5, item);
			toolStripMenuItem4.DropDownItems.Add(toolStripMenuItem5);
		}
		_menu.Items.Add(toolStripMenuItem4);
		ToolStripMenuItem toolStripMenuItem6 = new ToolStripMenuItem("程序规则  ·  " + _rules.Count);
		toolStripMenuItem6.Enabled = _rules.Count > 0;
		ToolStripMenuItem toolStripMenuItem7 = toolStripMenuItem6;
		foreach (WindowRule item2 in new List<WindowRule>(_rules.Values))
		{
			WindowRule r = item2;
			string text3 = Path.GetFileNameWithoutExtension(r.Exe).Replace("&", "&&");
			ToolStripMenuItem toolStripMenuItem8 = new ToolStripMenuItem(text3 + "    " + Modes.Summary(r.Smart, r.Alpha, r.Bg));
			toolStripMenuItem8.ToolTipText = r.Exe + " · " + r.ClassName;
			ToolStripMenuItem toolStripMenuItem9 = toolStripMenuItem8;
			Editor(toolStripMenuItem9, r.Smart, r.Alpha, r.Bg, delegate(bool smart, int? value)
			{
				EditRule(r, smart, value);
			});
			ToolStripMenuItem toolStripMenuItem10 = new ToolStripMenuItem("自动应用上限  ·  " + r.Slots);
			for (int j = 1; j <= 4; j++)
			{
				int i = j;
				toolStripMenuItem10.DropDownItems.Add(Choice(i + " 个窗口", delegate
				{
					SetRuleSlots(r, i);
				}, i == r.Slots));
			}
			toolStripMenuItem9.DropDownItems.Add(toolStripMenuItem10);
			toolStripMenuItem9.DropDownItems.Add(Choice("忘记此规则", delegate
			{
				ForgetRule(r);
			}, selected: false));
			toolStripMenuItem7.DropDownItems.Add(toolStripMenuItem9);
		}
		_menu.Items.Add(toolStripMenuItem7);
		_menu.Items.Add(new ToolStripSeparator());
		ToolStripMenuItem toolStripMenuItem11 = new ToolStripMenuItem("新程序默认值");
		Editor(toolStripMenuItem11, Settings.DefaultSmart, _alpha, _smartBg, delegate(bool smart, int? value)
		{
			if (!value.HasValue)
			{
				SetDefaultSmart(smart);
			}
			else if (smart)
			{
				SetDefaultBg(value.Value);
			}
			else
			{
				SetDefaultAlpha(value.Value);
			}
		});
		_menu.Items.Add(toolStripMenuItem11);
		_menu.Items.Add(Choice("记住程序设置", ToggleRemember, _remember));
		ToolStripMenuItem toolStripMenuItem12 = new ToolStripMenuItem("更多");
		toolStripMenuItem12.DropDownItems.Add(Choice("开机启动", ToggleAutoStart, IsAutoStartEnabled()));
		toolStripMenuItem12.DropDownItems.Add(Choice("全屏时暂停透明", delegate
		{
			SetAutoFullscreen(!_autoFullscreen);
		}, _autoFullscreen));
		toolStripMenuItem12.DropDownItems.Add(Choice("快捷键与说明", ShowAbout, selected: false));
		toolStripMenuItem12.DropDownItems.Add(Choice("打开配置文件夹", delegate
		{
			Process.Start("explorer.exe", Settings.Dir);
		}, selected: false));
		toolStripMenuItem12.DropDownItems.Add(Choice("恢复全部并清空规则…", ConfirmResetAll, selected: false));
		_menu.Items.Add(toolStripMenuItem12);
		_menu.Items.Add(Choice("退出并恢复窗口", ExitApp, selected: false));
	}

	private void ConfirmResetAll()
	{
		if (MessageBox.Show("恢复所有窗口并删除所有程序规则？", "大肥鱼透明美化", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
		{
			RestoreAllTargets();
		}
	}

	private void ShowAbout()
	{
		MessageBox.Show("Ctrl+Alt+1    普通透明，调整整窗\nCtrl+Alt+2    分层透明，调整背景层\nCtrl+Alt+T    按已有规则应用，否则使用新程序默认值\nCtrl+Alt+↑ / ↓    当前模式增减 5 个百分点\nCtrl+Alt+R    恢复当前窗口并移除\n\n不透明度越低，透出的背景越多。分层按颜色识别，动态内容建议用普通透明。", "大肥鱼透明美化 1.14.6", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
	}

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref InputTime time);

	private static int Age(long tick)
	{
		return Environment.TickCount - (int)tick;
	}

	private void StartSmartWorker()
	{
		_events = WindowChanged;
		_moving = Native.SetWinEventHook(10u, 11u, IntPtr.Zero, _events, 0u, 0u, 2u);
		_location = Native.SetWinEventHook(32779u, 32779u, IntPtr.Zero, _events, 0u, 0u, 2u);
		_foreground = Native.SetWinEventHook(3u, 3u, IntPtr.Zero, _events, 0u, 0u, 2u);
		_lastForeground = CurrentForeground();
		IntPtr receiver = _msg.Handle;
		Thread thread = new Thread((ThreadStart)delegate
		{
			Work(receiver);
		});
		thread.IsBackground = true;
		thread.Name = "WinOpacity renderer";
		Thread thread2 = thread;
		thread2.Start();
	}

	private void StopSmartWorker()
	{
		IntPtr[] array = new IntPtr[3] { _moving, _location, _foreground };
		foreach (IntPtr intPtr in array)
		{
			if (intPtr != IntPtr.Zero)
			{
				Native.UnhookWinEvent(intPtr);
			}
		}
		lock (_frames)
		{
			_stop = true;
			_requests.Clear();
			_ready.Clear();
			Monitor.PulseAll(_frames);
		}
	}

	private void Work(IntPtr receiver)
	{
		using CaptureSurface captureSurface = new CaptureSurface();
		while (true)
		{
			Frame frame;
			lock (_frames)
			{
				while (!_stop && _requests.Count == 0)
				{
					Monitor.Wait(_frames);
				}
				if (_stop)
				{
					break;
				}
				frame = _requests.Dequeue();
			}
			try
			{
				if (Native.GetPid(frame.Window) == frame.Pid && Native.IsWindowVisible(frame.Window) && !Native.IsIconic(frame.Window))
				{
					frame.Ok = captureSurface.Render(frame.Window, frame.Bounds, frame.Bg, frame.Player, frame.Pixels, out frame.Hash);
				}
			}
			catch (Exception ex)
			{
				Log.Write("抓帧失败: " + ex.Message);
			}
			lock (_frames)
			{
				if (_stop)
				{
					break;
				}
				_ready.Enqueue(frame);
			}
			Native.PostMessage(receiver, 32769, IntPtr.Zero, IntPtr.Zero);
		}
	}

	private static void Wake(Target t)
	{
		t.LastActivityTick = Environment.TickCount;
		if (t.PendingId == 0)
		{
			t.LastSmartTick = Environment.TickCount - 5000;
		}
		t.SmartStill = 0;
		t.CaptureFailed = false;
	}

	private void ShowOriginal(Target t)
	{
		if (t.HasLayer)
		{
			t.HasLayer = false;
			if (IsLive(t) && !t.Suspended && !ApplyAlpha(t))
			{
				Log.Write("恢复原窗失败 hwnd=" + t.Hwnd);
			}
		}
		if (t.Overlay != null && !t.Overlay.IsDisposed && t.Overlay.Visible)
		{
			t.Overlay.Hide();
		}
		t.SmartHash = 0;
	}

	private void WindowChanged(IntPtr hook, uint evt, IntPtr h, int obj, int child, uint thread, uint time)
	{
		if (_stop || obj != 0 || child != 0 || h == IntPtr.Zero)
		{
			return;
		}
		try
		{
			if (evt == 3 && IsSelectable(h))
			{
				_lastForeground = h;
			}
			if (!_targets.TryGetValue(h, out var value) || !value.Smart || value.Suspended || !IsLive(value))
			{
				return;
			}
			switch (evt)
			{
			case 10u:
				value.Moving = true;
				value.MoveTick = Environment.TickCount;
				value.PendingId = 0;
				ShowOriginal(value);
				break;
			case 11u:
				value.Moving = false;
				Wake(value);
				break;
			default:
			{
				if (value.HasLayer && !value.Moving && !Native.IsIconic(h) && LayerBounds.Read(h, out var b))
				{
					Align(value, b);
				}
				else if (!value.HasLayer && value.MinimizedHide && !value.Moving && !Native.IsIconic(h) && !Native.IsCloaked(h) && LayerBounds.Read(h, out var b2) && value.Overlay != null && !value.Overlay.IsDisposed && value.Overlay.SameSize(b2.W, b2.H))
				{
					value.MinimizedHide = false;
					if (value.Overlay.Reshow(b2.X, b2.Y, b2.W, b2.H, h))
					{
						value.HasLayer = true;
						ApplyAlpha(value);
					}
					Wake(value);
				}
				break;
			}
			}
		}
		catch (Exception ex)
		{
			Log.Write("定位失败: " + ex.Message);
		}
	}

	private void Align(Target t, LayerBounds b)
	{
		if (t.HasLayer)
		{
			SmartOverlay overlay = t.Overlay;
			if (overlay == null || !overlay.Visible || !overlay.SameSize(b.W, b.H))
			{
				ShowOriginal(t);
				Wake(t);
			}
			else if ((!overlay.HasBounds(b.X, b.Y, b.W, b.H) || !(Native.GetWindow(t.Hwnd, 3u) == overlay.Handle)) && !overlay.Reposition(t.Hwnd, b.X, b.Y, b.W, b.H))
			{
				ShowOriginal(t);
			}
		}
	}

	private void OnSmartTimerTick()
	{
		if (_targets.Count == 0 || _stop)
		{
			return;
		}
		DrainSmartResults();
		ScheduleSmart();
	}

	private void ScheduleSmart()
	{
		if (_targets.Count == 0 || _stop)
		{
			return;
		}
		InputTime inputTime = default(InputTime);
		inputTime.Size = 8u;
		InputTime time = inputTime;
		bool flag = GetLastInputInfo(ref time) && (uint)Age(time.Tick) < 450u;
		IntPtr foregroundWindow = Native.GetForegroundWindow();
		IntPtr intPtr = IntPtr.Zero;
		if (flag && Native.GetCursorPos(out var pt))
		{
			intPtr = Native.GetAncestor(Native.WindowFromPoint(pt), 2u);
		}
		foreach (Target item2 in new List<Target>(_targets.Values))
		{
			if (!item2.Smart || item2.Suspended)
			{
				continue;
			}
			try
			{
				if (!IsLive(item2) || !Native.IsWindowVisible(item2.Hwnd) || Native.IsIconic(item2.Hwnd) || Native.IsCloaked(item2.Hwnd))
				{
					item2.PendingId = 0;
					if (Native.IsIconic(item2.Hwnd) && item2.HasLayer)
					{
						item2.MinimizedHide = true;
					}
					ShowOriginal(item2);
					continue;
				}
				if (!item2.Moving)
				{
					goto IL_013c;
				}
				if (Age(item2.MoveTick) < 180 || Native.IsInMoveSize(item2.Hwnd, out var _))
				{
					continue;
				}
				item2.Moving = false;
				Wake(item2);
				goto IL_013c;
				IL_013c:
				if (!LayerBounds.Read(item2.Hwnd, out var b))
				{
					item2.PendingId = 0;
					ShowOriginal(item2);
					continue;
				}
								if (!item2.HasLayer && item2.MinimizedHide)
				{
					item2.MinimizedHide = false;
					if (item2.Overlay != null && !item2.Overlay.IsDisposed && item2.Overlay.SameSize(b.W, b.H) && item2.Overlay.Reshow(b.X, b.Y, b.W, b.H, item2.Hwnd))
					{
						item2.HasLayer = true;
						item2.LastActivityTick = Environment.TickCount;
						item2.LastSmartTick = Environment.TickCount - 5000;
						item2.SmartStill = 0;
						ApplyAlpha(item2);
					}
				}
Align(item2, b);
				if (item2.PendingId != 0)
				{
					if (Age(item2.LastSmartTick) > 800 && !item2.CaptureFailed)
					{
						ShowOriginal(item2);
						item2.CaptureFailed = true;
					}
					continue;
				}
				if (flag && (foregroundWindow == item2.Hwnd || intPtr == item2.Hwnd))
				{
					item2.LastActivityTick = Environment.TickCount;
				}
				bool flag2 = (uint)Age(item2.LastActivityTick) < 800u;
				int num = (item2.CaptureFailed ? 2000 : ((!item2.HasLayer) ? 45 : (flag2 ? 16 : ((item2.SmartStill < 4) ? 65 : ((item2.SmartStill < 10) ? 145 : ((foregroundWindow == item2.Hwnd) ? 300 : 800))))));
				if ((uint)Age(item2.LastSmartTick) >= num)
				{
					int num2 = b.W * b.H * 4;
					byte[] array = item2.Buffer;
					if (array == null || array.Length != num2)
					{
						array = new byte[num2];
					}
					item2.Buffer = null;
					if (++_serial == 0)
					{
						_serial++;
					}
					item2.PendingId = _serial;
					item2.LastSmartTick = Environment.TickCount;
					Frame frame = new Frame();
					frame.Window = item2.Hwnd;
					frame.Pid = item2.Pid;
					frame.Id = item2.PendingId;
					frame.Bounds = b;
					frame.Bg = item2.Bg;
					frame.Player = item2.ExternalOpacity;
					frame.Pixels = array;
					Frame item = frame;
					lock (_frames)
					{
						_requests.Enqueue(item);
						Monitor.Pulse(_frames);
					}
				}
			}
			catch (Exception ex)
			{
				FailFrame(item2, ex.Message);
			}
		}
	}

	private void FailFrame(Target t, string reason)
	{
		ShowOriginal(t);
		if (++t.Failures >= 3 && !t.CaptureFailed)
		{
			t.CaptureFailed = true;
			Log.Write("分层暂不可用，保留原窗 hwnd=" + t.Hwnd + " " + reason);
		}
	}

	private void DrainSmartResults()
	{
		while (true)
		{
			Frame frame;
			lock (_frames)
			{
				if (_ready.Count == 0)
				{
					break;
				}
				frame = _ready.Dequeue();
			}
			if (!_targets.TryGetValue(frame.Window, out var value) || value.PendingId != frame.Id)
			{
				continue;
			}
			value.PendingId = 0;
			try
			{
				if (value.Pid != frame.Pid || !value.Smart || value.Suspended || value.Moving || !IsLive(value) || !Native.IsWindowVisible(value.Hwnd) || Native.IsIconic(value.Hwnd) || Native.IsCloaked(value.Hwnd))
				{
					continue;
				}
				if (Age(value.LastSmartTick) > 800)
				{
					ShowOriginal(value);
					value.CaptureFailed = true;
					continue;
				}
				if (value.Bg != frame.Bg || !LayerBounds.Read(value.Hwnd, out var b) || !b.SameImage(frame.Bounds))
				{
					Wake(value);
					continue;
				}
				if (!frame.Ok)
				{
					FailFrame(value, "未取得有效图像");
					continue;
				}
				if (value.Overlay == null || value.Overlay.IsDisposed)
				{
					value.Overlay = new SmartOverlay();
				}
				if (value.HasLayer && value.SmartHash == frame.Hash && value.Overlay.SameSize(b.W, b.H))
				{
					value.SmartStill = Math.Min(100, value.SmartStill + 1);
					Align(value, b);
					continue;
				}
				ScheduleSmart();
				if (!value.Overlay.Present(frame.Pixels, b.W, b.H, b.X, b.Y, value.Hwnd))
				{
					FailFrame(value, "呈现失败");
					continue;
				}
				if (value.HasLayer)
				{
					goto IL_021a;
				}
				value.HasLayer = true;
				if (ApplyAlpha(value))
				{
					goto IL_021a;
				}
				FailFrame(value, "原窗口不支持");
				goto end_IL_0069;
				IL_021a:
				value.MinimizedHide = false;
				value.CaptureFailed = false;
				value.Failures = 0;
				value.SmartHash = frame.Hash;
				value.SmartStill = 0;
				end_IL_0069:;
			}
			catch (Exception ex)
			{
				FailFrame(value, ex.Message);
			}
			finally
			{
				if (value.Smart && !value.Suspended)
				{
					value.Buffer = frame.Pixels;
				}
			}
		}
		ScheduleSmart();
	}
}
internal sealed class SmartOverlay : Form
{
	private const int WS_EX_NOACTIVATE = 134217728;

	private const int WS_EX_TRANSPARENT = 32;

	private const int WM_MOUSEACTIVATE = 33;

	private const int MA_NOACTIVATE = 3;

	private const uint GW_HWNDPREV = 3u;

	private const long WS_EX_TOPMOST = 8L;

	private IntPtr _screenDc;

	private IntPtr _memDc;

	private IntPtr _dib;

	private IntPtr _dibBits;

	private IntPtr _oldObj;

	private int _dibW;

	private int _dibH;

	private int _lastX;

	private int _lastY;

	private int _lastW;

	private int _lastH;

	protected override bool ShowWithoutActivation => true;

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams createParams = base.CreateParams;
			createParams.ExStyle |= 134742176;
			return createParams;
		}
	}

	internal SmartOverlay()
	{
		base.AutoScaleMode = AutoScaleMode.None;
		base.FormBorderStyle = FormBorderStyle.None;
		base.ShowInTaskbar = false;
		base.StartPosition = FormStartPosition.Manual;
		base.MinimizeBox = false;
		base.MaximizeBox = false;
		base.ControlBox = false;
		Text = "WinOpacitySmart";
		BackColor = Color.Black;
		SetStyle(ControlStyles.Selectable, value: false);
		base.TabStop = false;
	}

	protected override void OnPaintBackground(PaintEventArgs e)
	{
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 33)
		{
			m.Result = new IntPtr(3);
		}
		else if (m.Msg == 736)
		{
			m.Result = IntPtr.Zero;
		}
		else
		{
			base.WndProc(ref m);
		}
	}

	private bool EnsureDib(int w, int h)
	{
		if (_screenDc == IntPtr.Zero)
		{
			_screenDc = Native.GetDC(IntPtr.Zero);
			if (_screenDc == IntPtr.Zero)
			{
				return false;
			}
		}
		if (_memDc == IntPtr.Zero)
		{
			_memDc = Native.CreateCompatibleDC(_screenDc);
			if (_memDc == IntPtr.Zero)
			{
				return false;
			}
		}
		if (_dib != IntPtr.Zero && (_dibW != w || _dibH != h))
		{
			if (_oldObj != IntPtr.Zero)
			{
				Native.SelectObject(_memDc, _oldObj);
				_oldObj = IntPtr.Zero;
			}
			Native.DeleteObject(_dib);
			_dib = IntPtr.Zero;
			_dibBits = IntPtr.Zero;
		}
		if (_dib == IntPtr.Zero)
		{
			Native.BITMAPINFOHEADER pbmi = default(Native.BITMAPINFOHEADER);
			pbmi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
			pbmi.biWidth = w;
			pbmi.biHeight = -h;
			pbmi.biPlanes = 1;
			pbmi.biBitCount = 32;
			pbmi.biCompression = 0u;
			_dib = Native.CreateDIBSection(_memDc, ref pbmi, 0u, out _dibBits, IntPtr.Zero, 0u);
			if (_dib == IntPtr.Zero || _dibBits == IntPtr.Zero)
			{
				_dib = IntPtr.Zero;
				return false;
			}
			_oldObj = Native.SelectObject(_memDc, _dib);
			_dibW = w;
			_dibH = h;
		}
		return true;
	}

	private void CleanupGdi()
	{
		try
		{
			if (_memDc != IntPtr.Zero)
			{
				if (_oldObj != IntPtr.Zero)
				{
					Native.SelectObject(_memDc, _oldObj);
					_oldObj = IntPtr.Zero;
				}
				if (_dib != IntPtr.Zero)
				{
					Native.DeleteObject(_dib);
					_dib = IntPtr.Zero;
				}
				Native.DeleteDC(_memDc);
				_memDc = IntPtr.Zero;
			}
			if (_screenDc != IntPtr.Zero)
			{
				Native.ReleaseDC(IntPtr.Zero, _screenDc);
				_screenDc = IntPtr.Zero;
			}
		}
		catch
		{
		}
	}

	protected override void Dispose(bool disposing)
	{
		CleanupGdi();
		base.Dispose(disposing);
	}

	internal bool Present(byte[] pixels, int w, int h, int x, int y, IntPtr target)
	{
		try
		{
			if (pixels == null || pixels.Length != (long)w * (long)h * 4 || !EnsureDib(w, h))
			{
				return false;
			}
			Marshal.Copy(pixels, 0, _dibBits, pixels.Length);
			Native.POINT pptDst = default(Native.POINT);
			pptDst.X = x;
			pptDst.Y = y;
			Native.SIZE psize = default(Native.SIZE);
			psize.cx = w;
			psize.cy = h;
			Native.POINT pptSrc = default(Native.POINT);
			Native.BLENDFUNCTION pblend = default(Native.BLENDFUNCTION);
			pblend.BlendOp = 0;
			pblend.BlendFlags = 0;
			pblend.SourceConstantAlpha = byte.MaxValue;
			pblend.AlphaFormat = 1;
			if (!base.IsHandleCreated)
			{
				CreateHandle();
			}
			if (!Native.UpdateLayeredWindow(base.Handle, _screenDc, ref pptDst, ref psize, _memDc, ref pptSrc, 0, ref pblend, 2u))
			{
				return false;
			}
			if (!base.Visible)
			{
				Show();
			}
			if (HasBounds(x, y, w, h) && Native.GetWindow(target, 3u) == base.Handle)
			{
				return true;
			}
			return PinAbove(target, x, y, w, h);
		}
		catch
		{
			return false;
		}
	}

	internal bool Reshow(int x, int y, int w, int h, IntPtr target)
	{
		try
		{
			if (_dib == IntPtr.Zero || _memDc == IntPtr.Zero || _screenDc == IntPtr.Zero || _dibW != w || _dibH != h || !base.IsHandleCreated)
			{
				return false;
			}
			Native.POINT pptDst = default(Native.POINT);
			pptDst.X = x;
			pptDst.Y = y;
			Native.SIZE psize = default(Native.SIZE);
			psize.cx = w;
			psize.cy = h;
			Native.POINT pptSrc = default(Native.POINT);
			Native.BLENDFUNCTION pblend = default(Native.BLENDFUNCTION);
			pblend.BlendOp = 0;
			pblend.BlendFlags = 0;
			pblend.SourceConstantAlpha = byte.MaxValue;
			pblend.AlphaFormat = 1;
			if (!Native.UpdateLayeredWindow(base.Handle, _screenDc, ref pptDst, ref psize, _memDc, ref pptSrc, 0, ref pblend, 2u))
			{
				return false;
			}
			if (!base.Visible)
			{
				Show();
			}
			if (HasBounds(x, y, w, h) && Native.GetWindow(target, 3u) == base.Handle)
			{
				return true;
			}
			return PinAbove(target, x, y, w, h);
		}
		catch
		{
			return false;
		}
	}
	internal bool PinAbove(IntPtr target, int x, int y, int w, int h)
	{
		if (base.IsDisposed || !base.IsHandleCreated)
		{
			return false;
		}
		IntPtr intPtr = Native.GetWindow(target, 3u);
		int num = 80;
		if (intPtr == base.Handle)
		{
			num |= 4;
			intPtr = IntPtr.Zero;
		}
		else if (intPtr == IntPtr.Zero)
		{
			long num2 = Native.GetWindowLongPtr(target, -20).ToInt64();
			intPtr = (((num2 & 8) != 0) ? new IntPtr(-1) : IntPtr.Zero);
		}
		bool flag = Native.SetWindowPos(base.Handle, intPtr, x, y, w, h, num);
		if (flag)
		{
			_lastX = x;
			_lastY = y;
			_lastW = w;
			_lastH = h;
		}
		return flag;
	}

	internal bool HasBounds(int x, int y, int w, int h)
	{
		if (_lastX == x && _lastY == y && _lastW == w)
		{
			return _lastH == h;
		}
		return false;
	}

	internal bool SameSize(int w, int h)
	{
		if (_lastW == w)
		{
			return _lastH == h;
		}
		return false;
	}

	internal bool Reposition(IntPtr target, int x, int y, int w, int h)
	{
		return PinAbove(target, x, y, w, h);
	}
}
internal static class SmartImage
{
	internal sealed class Palette
	{
		internal readonly int[] Hist = new int[32768];

		internal readonly int[] Run = new int[32768];

		internal readonly int[] SumR = new int[9];

		internal readonly int[] SumG = new int[9];

		internal readonly int[] SumB = new int[9];

		internal readonly int[] Total = new int[9];

		internal readonly int[] Keys = new int[9];

		internal readonly int[] Colors = new int[9];

		internal readonly ushort[] Nearby = new ushort[32768];

		internal byte[] Secondary;

		internal readonly int[] KeyIndex = new int[32768];
	}

	private const int Low = 3;

	private const int High = 12;

	[ThreadStatic]
	internal static Palette palette;

	internal static int HashOf(byte[] pixels)
	{
		if (pixels == null)
		{
			return 0;
		}
		uint num = 2166136261u;
		int num2 = pixels.Length;
		for (int i = 0; i + 3 < num2; i += 4)
		{
			uint num3 = (uint)(pixels[i] | (pixels[i + 1] << 8) | (pixels[i + 2] << 16) | (pixels[i + 3] << 24));
			num = (num ^ num3) * 16777619;
		}
		return (int)num;
	}

	private static int Bucket(int c)
	{
		return ((c >> 9) & 0x7C00) | ((c >> 6) & 0x3E0) | ((c >> 3) & 0x1F);
	}

	private static int Diff(int a, int b)
	{
		return Math.Max(Math.Abs((a & 0xFF) - (b & 0xFF)), Math.Max(Math.Abs(((a >> 8) & 0xFF) - ((b >> 8) & 0xFF)), Math.Abs((a >> 16) - (b >> 16))));
	}

	private static bool Neutral(int rgb)
	{
		int val = rgb >> 16;
		int val2 = (rgb >> 8) & 0xFF;
		int val3 = rgb & 0xFF;
		return Math.Max(val, Math.Max(val2, val3)) - Math.Min(val, Math.Min(val2, val3)) <= 32;
	}

	private static uint Premultiply(int rgb, int a)
	{
		if (a == 255)
		{
			return (uint)rgb | 0xFF000000u;
		}
		return (uint)((a << 24) | ((((rgb >> 16) * a + 127) / 255 << 16) | ((((rgb >> 8) & 0xFF) * a + 127) / 255 << 8) | (((rgb & 0xFF) * a + 127) / 255)));
	}

	internal unsafe static bool Compose(uint* src, int stride, int w, int h, int bg, bool player, byte[] output, out int hash)
	{
		hash = 0;
		if (src == null || w <= 0 || h <= 0 || stride < w || output == null || output.Length != (long)w * (long)h * 4)
		{
			return false;
		}
		Palette palette = SmartImage.palette ?? (SmartImage.palette = new Palette());
		int num = w * h;
		Array.Clear(palette.Hist, 0, palette.Hist.Length);
		int num2 = (int)(*src & 0xFFFFFF);
		bool flag = true;
		for (int i = 0; i < h; i++)
		{
			uint* ptr = src + i * stride;
			for (int j = 0; j < w; j++)
			{
				int num3 = (int)(ptr[j] & 0xFFFFFF);
				if (num3 != num2)
				{
					flag = false;
				}
				palette.Hist[Bucket(num3)]++;
			}
		}
		int num4 = 0;
		for (int k = 1; k < palette.Hist.Length; k++)
		{
			if (palette.Hist[k] > palette.Hist[num4])
			{
				num4 = k;
			}
		}
		if (flag)
		{
			return false;
		}
		Array.Clear(palette.Run, 0, palette.Run.Length);
		for (int l = 0; l < h; l++)
		{
			uint* ptr2 = src + l * stride;
			int num5 = -1;
			int num6 = 0;
			for (int m = 0; m < w; m++)
			{
				int num7 = Bucket((int)(ptr2[m] & 0xFFFFFF));
				if (num7 == num5)
				{
					num6++;
					continue;
				}
				if (num6 >= 24)
				{
					palette.Run[num5] += num6;
				}
				num5 = num7;
				num6 = 1;
			}
			if (num6 >= 24)
			{
				palette.Run[num5] += num6;
			}
		}
		int num8 = 0;
		palette.Keys[num8++] = num4;
		int num9 = Math.Max(300, num / 200);
		for (int n = 0; n < 8; n++)
		{
			int num10 = -1;
			int num11 = 0;
			for (int num12 = 0; num12 < palette.Run.Length; num12++)
			{
				if (palette.Run[num12] < num9 || palette.Hist[num12] < num / 100 || palette.Run[num12] <= num11)
				{
					continue;
				}
				bool flag2 = false;
				for (int num13 = 0; num13 < num8; num13++)
				{
					if (palette.Keys[num13] == num12)
					{
						flag2 = true;
						break;
					}
				}
				if (!flag2)
				{
					num10 = num12;
					num11 = palette.Run[num12];
				}
			}
			if (num10 < 0)
			{
				break;
			}
			palette.Keys[num8++] = num10;
		}
		Array.Clear(palette.KeyIndex, 0, palette.KeyIndex.Length);
		for (int n = 0; n < num8; n++)
		{
			palette.KeyIndex[palette.Keys[n]] = n + 1;
		}
		for (int num14 = 0; num14 < num8; num14++)
		{
			palette.SumR[num14] = (palette.SumG[num14] = (palette.SumB[num14] = (palette.Total[num14] = 0)));
		}
		for (int num15 = num8; num15 < 9; num15++)
		{
			palette.Colors[num15] = -1;
		}
		if ((long)w * (long)h >= 150000L && h >= 64)
		{
			int[] parR = new int[9];
			int[] parG = new int[9];
			int[] parB = new int[9];
			int[] parT = new int[9];
			object parGate = new object();
			IntPtr parAddr = (IntPtr)src;
			int parStride = stride;
			int[] parKey = palette.KeyIndex;
			System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, h, 8), delegate(Tuple<int, int> parRange)
			{
				int[] locR = new int[9];
				int[] locG = new int[9];
				int[] locB = new int[9];
				int[] locT = new int[9];
				unsafe
				{
					for (int parRow = parRange.Item1; parRow < parRange.Item2; parRow++)
					{
						uint* parPtr = (uint*)parAddr + (long)parRow * parStride;
						for (int parCol = 0; parCol < w; parCol++)
						{
							int parC = (int)(parPtr[parCol] & 0xFFFFFF);
							int parIdx = parKey[Bucket(parC)];
							if (parIdx > 0)
							{
								parIdx--;
								locR[parIdx] += (parC >> 16) & 0xFF;
								locG[parIdx] += (parC >> 8) & 0xFF;
								locB[parIdx] += parC & 0xFF;
								locT[parIdx]++;
							}
						}
					}
				}
				lock (parGate)
				{
					for (int parI = 0; parI < 9; parI++)
					{
						parR[parI] += locR[parI];
						parG[parI] += locG[parI];
						parB[parI] += locB[parI];
						parT[parI] += locT[parI];
					}
				}
			});
			for (int parI2 = 0; parI2 < 9; parI2++)
			{
				palette.SumR[parI2] = parR[parI2];
				palette.SumG[parI2] = parG[parI2];
				palette.SumB[parI2] = parB[parI2];
				palette.Total[parI2] = parT[parI2];
			}
		}
		else
		{
			for (int num16 = 0; num16 < h; num16++)
			{
				uint* ptr3 = src + num16 * stride;
				for (int num17 = 0; num17 < w; num17++)
				{
					int num18 = (int)(ptr3[num17] & 0xFFFFFF);
					int num19 = Bucket(num18);
					int num20 = palette.KeyIndex[num19] - 1;
					if (num20 >= 0)
					{
						palette.SumR[num20] += (num18 >> 16) & 0xFF;
						palette.SumG[num20] += (num18 >> 8) & 0xFF;
						palette.SumB[num20] += num18 & 0xFF;
						palette.Total[num20]++;
					}
				}
			}
		}
		if (palette.Total[0] <= 0)
		{
			return false;
		}
		for (int num22 = 0; num22 < num8; num22++)
		{
			if (palette.Total[num22] <= 0)
			{
				palette.Colors[num22] = -1;
			}
			else
			{
				palette.Colors[num22] = (palette.SumR[num22] / palette.Total[num22] << 16) | (palette.SumG[num22] / palette.Total[num22] << 8) | (palette.SumB[num22] / palette.Total[num22]);
			}
		}
		int num23 = 0;
		for (int num24 = 1; num24 < num8; num24++)
		{
			if (palette.Colors[num24] >= 0)
			{
				if (Diff(palette.Colors[num24], palette.Colors[0]) > 28 && !Neutral(palette.Colors[num24]))
				{
					palette.Colors[num24] = -1;
				}
				else
				{
					num23++;
				}
			}
		}
		Array.Clear(palette.Nearby, 0, palette.Nearby.Length);
		for (int num25 = 0; num25 < num8; num25++)
		{
			if (palette.Colors[num25] < 0)
			{
				continue;
			}
			int num26 = palette.Keys[num25];
			int num27 = num26 >> 10;
			int num28 = (num26 >> 5) & 0x1F;
			int num29 = num26 & 0x1F;
			for (int num30 = Math.Max(0, num27 - 7); num30 <= Math.Min(31, num27 + 7); num30++)
			{
				for (int num31 = Math.Max(0, num28 - 7); num31 <= Math.Min(31, num28 + 7); num31++)
				{
					for (int num32 = Math.Max(0, num29 - 7); num32 <= Math.Min(31, num29 + 7); num32++)
					{
						palette.Nearby[num30 * 1024 + num31 * 32 + num32] |= (ushort)(1 << num25);
					}
				}
			}
		}
		int num33 = ((!player) ? 1 : 13);
		int num34 = Math.Max(0, (int)Math.Round(((double)Modes.Clamp(layered: true, bg) * 2.55 - (double)num33) * 255.0 / (double)(255 - num33)));
		if (num >= 150000 && h >= 64)
		{
			int[] rowHash = new int[h];
			IntPtr srcBase = (IntPtr)src;
			int rowStride = stride;
			ushort[] nearbyTab = palette.Nearby;
			int[] colorTab = palette.Colors;
			int lowA = num34;
			fixed (byte* outBase = output)
			{
				IntPtr outAddr = (IntPtr)outBase;
				System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, h, 8), delegate(Tuple<int, int> range)
				{
					unsafe
					{
						for (int row = range.Item1; row < range.Item2; row++)
						{
							uint* rowSrc = (uint*)srcBase + (long)row * rowStride;
							uint* rowOut = (uint*)outAddr + (long)row * w;
							int prevColor = -1;
							uint outVal = 0u;
							uint rowH = 2166136261u;
							for (int j = 0; j < w; j++)
							{
								int c = (int)(rowSrc[j] & 0xFFFFFF);
								if (c != prevColor)
								{
									prevColor = c;
									int dist = 12;
									int mask = nearbyTab[Bucket(c)];
									int ci = 0;
									while (mask != 0 && dist > 3)
									{
										if ((mask & 1) != 0)
										{
											dist = Math.Min(dist, Diff(c, colorTab[ci]));
										}
										ci++;
										mask >>= 1;
									}
									int aa = (dist <= 3) ? lowA : ((dist >= 12) ? 255 : (lowA + (255 - lowA) * (dist - 3) / 9));
									outVal = Premultiply(c, aa);
								}
								rowOut[j] = outVal;
								rowH = (rowH ^ outVal) * 16777619u;
							}
							rowHash[row] = (int)rowH;
						}
					}
				});
			}
			uint total = 2166136261u;
			for (int r = 0; r < h; r++)
			{
				total = (total ^ (uint)rowHash[r]) * 16777619u;
			}
			hash = (int)total;
			return true;
		}
		int num35 = -1;
		uint num36 = 0u;
		uint num37 = 2166136261u;
		fixed (byte* ptr4 = output)
		{
			uint* ptr5 = (uint*)ptr4;
			for (int num38 = 0; num38 < h; num38++)
			{
				uint* ptr6 = src + num38 * stride;
				for (int num39 = 0; num39 < w; num39++)
				{
					int num40 = (int)(ptr6[num39] & 0xFFFFFF);
					if (num40 != num35)
					{
						num35 = num40;
						int num41 = 12;
						int num42 = palette.Nearby[Bucket(num40)];
						int num43 = 0;
						while (num42 != 0 && num41 > 3)
						{
							if (((uint)num42 & (true ? 1u : 0u)) != 0)
							{
								num41 = Math.Min(num41, Diff(num40, palette.Colors[num43]));
							}
							num43++;
							num42 >>= 1;
						}
						int a = ((num41 <= 3) ? num34 : ((num41 >= 12) ? 255 : (num34 + (255 - num34) * (num41 - 3) / 9)));
						num36 = Premultiply(num40, a);
					}
					uint* num44 = ptr5;
					ptr5 = num44 + 1;
					*num44 = num36;
					num37 = (num37 ^ num36) * 16777619;
				}
			}
		}
		hash = (int)num37;
		return true;
	}
}
internal sealed class MessageWindow : NativeWindow
{
	internal const string WindowTitle = "WinOpacity_Hidden";

	internal event Action<int> Hotkey;

	internal event Action<string> Command;

	internal event Action SmartReady;

	internal void CreateHandleEx()
	{
		CreateParams createParams = new CreateParams();
		createParams.Caption = "WinOpacity_Hidden";
		createParams.Style = int.MinValue;
		createParams.ExStyle = 128;
		createParams.X = -10000;
		createParams.Y = -10000;
		createParams.Width = 0;
		createParams.Height = 0;
		CreateHandle(createParams);
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 32769)
		{
			if (this.SmartReady != null)
			{
				this.SmartReady();
			}
		}
		else if (m.Msg == 786)
		{
			if (this.Hotkey != null)
			{
				this.Hotkey(m.WParam.ToInt32());
			}
		}
		else if (m.Msg == 74)
		{
			try
			{
				Native.COPYDATASTRUCT cOPYDATASTRUCT = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(Native.COPYDATASTRUCT));
				string text = Marshal.PtrToStringAnsi(cOPYDATASTRUCT.lpData, cOPYDATASTRUCT.cbData);
				if (text != null)
				{
					string text2 = text;
					char[] trimChars = new char[1];
					text = text2.TrimEnd(trimChars).Trim();
					if (text.Length > 0 && this.Command != null)
					{
						this.Command(text);
					}
				}
			}
			catch (Exception ex)
			{
				Log.Write("读取命令失败: " + ex.Message);
			}
			m.Result = new IntPtr(1);
		}
		else
		{
			base.WndProc(ref m);
		}
	}
}
internal static class Native
{
	internal struct RECT
	{
		internal int Left;

		internal int Top;

		internal int Right;

		internal int Bottom;
	}

	internal struct MONITORINFO
	{
		internal int cbSize;

		internal RECT rcMonitor;

		internal RECT rcWork;

		internal uint dwFlags;
	}

	internal struct COPYDATASTRUCT
	{
		internal IntPtr dwData;

		internal int cbData;

		internal IntPtr lpData;
	}

	internal delegate void WinEventProc(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

	internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

	internal struct GUITHREADINFO
	{
		internal int cbSize;

		internal uint flags;

		internal IntPtr hwndActive;

		internal IntPtr hwndFocus;

		internal IntPtr hwndCapture;

		internal IntPtr hwndMenuOwner;

		internal IntPtr hwndMoveSize;

		internal IntPtr hwndCaret;

		internal RECT rcCaret;
	}

	internal struct BITMAPINFOHEADER
	{
		internal uint biSize;

		internal int biWidth;

		internal int biHeight;

		internal ushort biPlanes;

		internal ushort biBitCount;

		internal uint biCompression;

		internal uint biSizeImage;

		internal int biXPelsPerMeter;

		internal int biYPelsPerMeter;

		internal uint biClrUsed;

		internal uint biClrImportant;
	}

	internal struct POINT
	{
		internal int X;

		internal int Y;
	}

	internal struct SIZE
	{
		internal int cx;

		internal int cy;
	}

	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	internal struct BLENDFUNCTION
	{
		internal byte BlendOp;

		internal byte BlendFlags;

		internal byte SourceConstantAlpha;

		internal byte AlphaFormat;
	}

	internal const int GWL_STYLE = -16;

	internal const int GWL_EXSTYLE = -20;

	internal const int WS_CAPTION = 12582912;

	internal const int WS_POPUP = int.MinValue;

	internal const int WS_EX_LAYERED = 524288;

	internal const int WS_EX_TOOLWINDOW = 128;

	internal const uint LWA_COLORKEY = 1u;

	internal const uint LWA_ALPHA = 2u;

	internal const int WM_HOTKEY = 786;

	internal const int WM_COPYDATA = 74;

	internal const int WM_QINGYIN_OPACITY = 32849;

	internal const int SWP_NOACTIVATE = 16;

	internal const int SWP_NOZORDER = 4;

	internal const int SWP_SHOWWINDOW = 64;

	internal const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

	internal const int DWMWA_CLOAKED = 14;

	internal const uint MONITOR_DEFAULTTONEAREST = 2u;

	internal const uint SMTO_ABORTIFHUNG = 2u;

	internal const uint GW_CHILD = 5u;

	internal const uint GW_HWNDNEXT = 2u;

	internal const int WM_DPICHANGED = 736;

	internal const int EVENT_OBJECT_SHOW = 32770;

	internal const int EVENT_OBJECT_HIDE = 32771;

	internal const int EVENT_OBJECT_REORDER = 32772;

	internal const int EVENT_OBJECT_LOCATIONCHANGE = 32779;

	internal const int EVENT_SYSTEM_MOVESIZESTART = 10;

	internal const int EVENT_SYSTEM_MOVESIZEEND = 11;

	internal const uint WINEVENT_OUTOFCONTEXT = 0u;

	internal const uint WINEVENT_SKIPOWNPROCESS = 2u;

	internal const uint GUI_INMOVESIZE = 2u;

	internal const uint PW_RENDERFULLCONTENT = 2u;

	internal const uint ULW_ALPHA = 2u;

	internal const byte AC_SRC_OVER = 0;

	internal const byte AC_SRC_ALPHA = 1;

	internal const int WM_SMART_READY = 32769;

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

	[DllImport("user32.dll")]
	internal static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventProc lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

	[DllImport("user32.dll")]
	internal static extern bool UnhookWinEvent(IntPtr hWinEventHook);

	[DllImport("user32.dll")]
	internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

	[DllImport("user32.dll")]
	internal static extern IntPtr GetWindow(IntPtr hWnd, uint command);

	[DllImport("user32.dll")]
	internal static extern bool IsWindow(IntPtr hWnd);

	[DllImport("user32.dll")]
	internal static extern bool IsWindowVisible(IntPtr hWnd);

	[DllImport("user32.dll")]
	internal static extern bool IsIconic(IntPtr hWnd);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	internal static extern int GetWindowTextLengthW(IntPtr hWnd);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	internal static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int maxCount);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	internal static extern int GetClassNameW(IntPtr hWnd, StringBuilder name, int maxCount);

	[DllImport("user32.dll")]
	internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int pid);

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
	private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

	[DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
	private static extern int GetWindowLong32(IntPtr hWnd, int index);

	internal static IntPtr GetWindowLongPtr(IntPtr hWnd, int index)
	{
		if (IntPtr.Size == 8)
		{
			return GetWindowLongPtr64(hWnd, index);
		}
		return new IntPtr(GetWindowLong32(hWnd, index));
	}

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
	private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
	private static extern int SetWindowLong32(IntPtr hWnd, int index, int value);

	internal static IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value)
	{
		if (IntPtr.Size == 8)
		{
			return SetWindowLongPtr64(hWnd, index, value);
		}
		return new IntPtr(SetWindowLong32(hWnd, index, value.ToInt32()));
	}

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint colorKey, byte alpha, uint flags);

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool GetLayeredWindowAttributes(IntPtr hWnd, out uint colorKey, out byte alpha, out uint flags);

	[DllImport("user32.dll")]
	internal static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

	[DllImport("user32.dll")]
	internal static extern bool GetCursorPos(out POINT pt);

	[DllImport("user32.dll")]
	internal static extern IntPtr WindowFromPoint(POINT pt);

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, int flags);

	[DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
	private static extern int DwmGetWindowAttributeRect(IntPtr hwnd, int attribute, out RECT value, int size);

	[DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
	private static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int attribute, out int value, int size);

	internal static bool GetVisibleBounds(IntPtr hwnd, out RECT rect)
	{
		rect = default(RECT);
		try
		{
			if (DwmGetWindowAttributeRect(hwnd, 9, out var value, Marshal.SizeOf(typeof(RECT))) == 0 && value.Right > value.Left && value.Bottom > value.Top)
			{
				rect = value;
				return true;
			}
		}
		catch
		{
		}
		return GetWindowRect(hwnd, out rect);
	}

	internal static bool IsCloaked(IntPtr hwnd)
	{
		try
		{
			if (DwmGetWindowAttributeInt(hwnd, 14, out var value, 4) == 0)
			{
				return value != 0;
			}
		}
		catch
		{
		}
		return false;
	}

	[DllImport("user32.dll")]
	private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO info);

	internal static bool IsInMoveSize(IntPtr hwnd, out bool known)
	{
		known = false;
		try
		{
			if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
			{
				return false;
			}
			int pid;
			uint windowThreadProcessId = GetWindowThreadProcessId(hwnd, out pid);
			if (windowThreadProcessId == 0)
			{
				return false;
			}
			GUITHREADINFO info = default(GUITHREADINFO);
			info.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
			if (!GetGUIThreadInfo(windowThreadProcessId, ref info))
			{
				return false;
			}
			known = true;
			return (info.flags & 2) != 0;
		}
		catch
		{
			return false;
		}
	}

	[DllImport("user32.dll")]
	internal static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	internal static extern bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	internal static extern IntPtr FindWindowW(string className, string windowName);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

	[DllImport("user32.dll")]
	internal static extern bool DestroyIcon(IntPtr hIcon);

	internal static IntPtr FindWindow(string className, string windowName)
	{
		return FindWindowW(className, windowName);
	}

	internal static bool SendCommand(IntPtr hwnd, string command)
	{
		IntPtr intPtr = Marshal.StringToHGlobalAnsi(command);
		IntPtr intPtr2 = IntPtr.Zero;
		try
		{
			COPYDATASTRUCT structure = default(COPYDATASTRUCT);
			structure.dwData = new IntPtr(1);
			structure.cbData = Encoding.Default.GetByteCount(command);
			structure.lpData = intPtr;
			intPtr2 = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(COPYDATASTRUCT)));
			Marshal.StructureToPtr(structure, intPtr2, fDeleteOld: false);
			IntPtr result;
			IntPtr intPtr3 = SendMessageTimeoutW(hwnd, 74, IntPtr.Zero, intPtr2, 2u, 3000u, out result);
			return intPtr3 != IntPtr.Zero;
		}
		catch
		{
			return false;
		}
		finally
		{
			if (intPtr2 != IntPtr.Zero)
			{
				Marshal.FreeHGlobal(intPtr2);
			}
			Marshal.FreeHGlobal(intPtr);
		}
	}

	internal static int GetPid(IntPtr hwnd)
	{
		GetWindowThreadProcessId(hwnd, out var pid);
		return pid;
	}

	internal static string GetTitle(IntPtr hwnd)
	{
		try
		{
			int windowTextLengthW = GetWindowTextLengthW(hwnd);
			if (windowTextLengthW <= 0)
			{
				return "";
			}
			StringBuilder stringBuilder = new StringBuilder(windowTextLengthW + 2);
			GetWindowTextW(hwnd, stringBuilder, stringBuilder.Capacity);
			return stringBuilder.ToString();
		}
		catch
		{
			return "";
		}
	}

	internal static string GetClass(IntPtr hwnd)
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder(256);
			GetClassNameW(hwnd, stringBuilder, stringBuilder.Capacity);
			return stringBuilder.ToString();
		}
		catch
		{
			return "";
		}
	}

	internal static bool IsTingYuPlayer(IntPtr hwnd)
	{
		string @class = GetClass(hwnd);
		if (@class.StartsWith("HwndWrapper[TingYuPlayer.exe;", StringComparison.OrdinalIgnoreCase) || @class.StartsWith("HwndWrapper[QingYinPlayer.exe;", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		string title = GetTitle(hwnd);
		if (!(title == "听屿 · TingYu") && !(title == "听屿"))
		{
			return title.EndsWith("· 听屿");
		}
		return true;
	}

	internal static string RuleClass(IntPtr hwnd, string cls)
	{
		if (!IsTingYuPlayer(hwnd))
		{
			return cls;
		}
		return "TingYuPlayer";
	}

	internal static bool SetQingYinOpacity(IntPtr hwnd, byte alpha)
	{
		IntPtr result;
		IntPtr intPtr = SendMessageTimeoutW(hwnd, 32849, new IntPtr(alpha), IntPtr.Zero, 2u, 1500u, out result);
		if (intPtr != IntPtr.Zero)
		{
			return result == new IntPtr(1);
		}
		return false;
	}

	internal static bool IsShellWindow(IntPtr hwnd)
	{
		string @class = GetClass(hwnd);
		switch (@class)
		{
		default:
			return @class == "NotifyIconOverflowWindow";
		case "Progman":
		case "WorkerW":
		case "Shell_TrayWnd":
		case "Shell_SecondaryTrayWnd":
			return true;
		}
	}

	internal static bool IsFullscreen(IntPtr hwnd)
	{
		if (!IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
		{
			return false;
		}
		if (!GetWindowRect(hwnd, out var rect))
		{
			return false;
		}
		if (rect.Right - rect.Left < 200 || rect.Bottom - rect.Top < 200)
		{
			return false;
		}
		IntPtr intPtr = MonitorFromWindow(hwnd, 2u);
		if (intPtr == IntPtr.Zero)
		{
			return false;
		}
		MONITORINFO info = default(MONITORINFO);
		info.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
		if (!GetMonitorInfoW(intPtr, ref info))
		{
			return false;
		}
		if (Math.Abs(rect.Left - info.rcMonitor.Left) > 2)
		{
			return false;
		}
		if (Math.Abs(rect.Top - info.rcMonitor.Top) > 2)
		{
			return false;
		}
		if (Math.Abs(rect.Right - info.rcMonitor.Right) > 2)
		{
			return false;
		}
		if (Math.Abs(rect.Bottom - info.rcMonitor.Bottom) > 2)
		{
			return false;
		}
		long num = GetWindowLongPtr(hwnd, -16).ToInt64();
		if ((num & 0xC00000) == 12582912)
		{
			return false;
		}
		return true;
	}

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, uint dwFlags);

	[DllImport("user32.dll")]
	internal static extern IntPtr GetDC(IntPtr hwnd);

	[DllImport("user32.dll")]
	internal static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

	[DllImport("gdi32.dll", SetLastError = true)]
	internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);

	[DllImport("gdi32.dll", SetLastError = true)]
	internal static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);

	[DllImport("gdi32.dll")]
	internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

	[DllImport("gdi32.dll")]
	internal static extern bool DeleteDC(IntPtr hdc);

	[DllImport("gdi32.dll")]
	internal static extern bool DeleteObject(IntPtr obj);

	[DllImport("user32.dll")]
	internal static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

	[DllImport("user32.dll", SetLastError = true)]
	internal static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
internal static class Modes
{
	internal static int Clamp(bool layered, int value)
	{
		if (!layered)
		{
			return Math.Max(10, Math.Min(95, value));
		}
		return Math.Max(1, Math.Min(90, value));
	}

	internal static void Configure(Target t, WindowRule saved, bool? mode, int? whole, int? background)
	{
		t.Smart = mode ?? saved?.Smart ?? t.Smart;
		t.Alpha = Clamp(layered: false, whole ?? saved?.Alpha ?? t.Alpha);
		t.Bg = Clamp(layered: true, background ?? saved?.Bg ?? t.Bg);
		if (saved != null)
		{
			t.RuleKey = saved.Key;
		}
	}

	internal static byte BaseAlpha(bool layered, bool ready, bool player, int whole)
	{
		if (!layered)
		{
			return (byte)Math.Round((double)Clamp(layered: false, whole) * 255.0 / 100.0);
		}
		if (ready)
		{
			if (!player)
			{
				return 1;
			}
			return 13;
		}
		return byte.MaxValue;
	}

	internal static string Summary(bool smart, int whole, int bg)
	{
		if (!smart)
		{
			return "普通 · 整窗 " + whole + "%";
		}
		return "分层 · 背景 " + bg + "%";
	}
}
internal struct LayerBounds
{
	internal int X;

	internal int Y;

	internal int W;

	internal int H;

	internal int OffsetX;

	internal int OffsetY;

	internal int FullW;

	internal int FullH;

	internal bool Valid
	{
		get
		{
			if (W >= 16 && H >= 16 && FullW <= 8192 && FullH <= 8192 && (long)FullW * (long)FullH <= 36000000 && OffsetX >= 0 && OffsetY >= 0 && W <= FullW - OffsetX)
			{
				return H <= FullH - OffsetY;
			}
			return false;
		}
	}

	internal static bool Read(IntPtr h, out LayerBounds b)
	{
		b = default(LayerBounds);
		if (!Native.GetWindowRect(h, out var rect) || !Native.GetVisibleBounds(h, out var v))
		{
			return false;
		}
		v.Left = Math.Max(v.Left, rect.Left);
		v.Top = Math.Max(v.Top, rect.Top);
		v.Right = Math.Min(v.Right, rect.Right);
		v.Bottom = Math.Min(v.Bottom, rect.Bottom);
		Native.MONITORINFO mONITORINFO = default(Native.MONITORINFO);
		mONITORINFO.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
		Native.MONITORINFO info = mONITORINFO;
		if (Native.GetMonitorInfoW(Native.MonitorFromWindow(h, 2u), ref info))
		{
			ReserveShellEdges(ref v, info.rcMonitor);
		}
		b.X = v.Left;
		b.Y = v.Top;
		b.W = v.Right - b.X;
		b.H = v.Bottom - b.Y;
		b.FullW = rect.Right - rect.Left;
		b.FullH = rect.Bottom - rect.Top;
		b.OffsetX = b.X - rect.Left;
		b.OffsetY = b.Y - rect.Top;
		return b.Valid;
	}

	internal static void ReserveShellEdges(ref Native.RECT v, Native.RECT m)
	{
		if (v.Left <= m.Left + 2 && v.Top <= m.Top + 2 && v.Right >= m.Right - 2 && v.Bottom >= m.Bottom - 2)
		{
			if (v.Left >= m.Left - 16)
			{
				v.Left = m.Left + 2;
			}
			if (v.Top >= m.Top - 16)
			{
				v.Top = m.Top + 2;
			}
			if (v.Right <= m.Right + 16)
			{
				v.Right = m.Right - 2;
			}
			if (v.Bottom <= m.Bottom + 16)
			{
				v.Bottom = m.Bottom - 2;
			}
		}
	}

	internal bool SameImage(LayerBounds other)
	{
		if (W == other.W && H == other.H && FullW == other.FullW && FullH == other.FullH && OffsetX == other.OffsetX)
		{
			return OffsetY == other.OffsetY;
		}
		return false;
	}
}
internal sealed class CaptureSurface : IDisposable
{
	private IntPtr dc;

	private IntPtr bitmap;

	private IntPtr previous;

	private IntPtr bits;

	private int width;

	private int height;

	[DllImport("gdi32.dll")]
	private static extern bool GdiFlush();

	[DllImport("user32.dll")]
	private static extern bool IsHungAppWindow(IntPtr hwnd);

	public void Dispose()
	{
		if (dc != IntPtr.Zero && previous != IntPtr.Zero)
		{
			Native.SelectObject(dc, previous);
		}
		if (bitmap != IntPtr.Zero)
		{
			Native.DeleteObject(bitmap);
		}
		if (dc != IntPtr.Zero)
		{
			Native.DeleteDC(dc);
		}
		dc = (bitmap = (previous = (bits = IntPtr.Zero)));
		width = (height = 0);
	}

	private bool Allocate(int w, int h)
	{
		if (width == w && height == h)
		{
			return true;
		}
		Dispose();
		dc = Native.CreateCompatibleDC(IntPtr.Zero);
		if (dc == IntPtr.Zero)
		{
			return false;
		}
		Native.BITMAPINFOHEADER bITMAPINFOHEADER = default(Native.BITMAPINFOHEADER);
		bITMAPINFOHEADER.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
		bITMAPINFOHEADER.biWidth = w;
		bITMAPINFOHEADER.biHeight = -h;
		bITMAPINFOHEADER.biPlanes = 1;
		bITMAPINFOHEADER.biBitCount = 32;
		Native.BITMAPINFOHEADER pbmi = bITMAPINFOHEADER;
		bitmap = Native.CreateDIBSection(dc, ref pbmi, 0u, out bits, IntPtr.Zero, 0u);
		if (bitmap == IntPtr.Zero || bits == IntPtr.Zero)
		{
			return false;
		}
		previous = Native.SelectObject(dc, bitmap);
		if (previous == IntPtr.Zero || previous == new IntPtr(-1))
		{
			return false;
		}
		width = w;
		height = h;
		return true;
	}

	[DllImport("gdi32.dll")]
	private static extern bool PatBlt(IntPtr hdc, int x, int y, int w, int h, uint op);

	internal unsafe bool Render(IntPtr hwnd, LayerBounds b, int bg, bool player, byte[] output, out int hash)
	{
		hash = 0;
		if (!b.Valid || IsHungAppWindow(hwnd) || !Allocate(b.FullW, b.FullH))
		{
			return false;
		}
		for (int i = 0; i < 2; i++)
		{
			if (!PatBlt(dc, 0, 0, width, height, 66u))
			{
				return false;
			}
			GdiFlush();
			bool flag = Native.PrintWindow(hwnd, dc, (i == 0) ? 2u : 0u);
			GdiFlush();
			uint* src = (uint*)((byte*)(void*)bits + (nint)(b.OffsetY * width) * (nint)4 + (nint)b.OffsetX * (nint)4);
			if (flag && SmartImage.Compose(src, width, b.W, b.H, bg, player, output, out hash))
			{
				return true;
			}
		}
		return false;
	}
}
