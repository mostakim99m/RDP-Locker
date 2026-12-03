// RDP Locker non-UI parts: config file (same as the Python version), rotating
// log, Task Manager switch, RDP session state, Windows startup, crash restart.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using Suite.Core;

namespace RDPLocker
{
    static class AppInfo
    {
        public const string Name = "RDP Locker";
        public const string Version = "4.0";
        public const string Developer = "Mostakim Alam";
        public const int MinPasswordLength = 6;
        public const int MaxAttempts = 5;
        public const int LockoutSeconds = 15;
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RDPLocker");
    }

    /// <summary>%APPDATA%\RDPLocker\config.json — salted PBKDF2 hashes, never plain passwords.</summary>
    sealed class LockerConfig
    {
        public static readonly string FilePath = Path.Combine(AppInfo.Dir, "config.json");

        public string UnlockSalt, UnlockHash, PanicSalt, PanicHash;
        public bool StartWithWindows;
        Dictionary<string, object> raw = new Dictionary<string, object>();

        public bool IsComplete =>
            !string.IsNullOrEmpty(UnlockSalt) && !string.IsNullOrEmpty(UnlockHash) &&
            !string.IsNullOrEmpty(PanicSalt) && !string.IsNullOrEmpty(PanicHash);

        public static LockerConfig Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                var d = MiniJson.Obj(MiniJson.Parse(File.ReadAllText(FilePath)));
                if (d == null) return null;
                var c = new LockerConfig
                {
                    raw = d,
                    UnlockSalt = MiniJson.GetString(d, "unlock_salt", null),
                    UnlockHash = MiniJson.GetString(d, "unlock_hash", null),
                    PanicSalt = MiniJson.GetString(d, "panic_salt", null),
                    PanicHash = MiniJson.GetString(d, "panic_hash", null),
                    StartWithWindows = MiniJson.GetBool(d, "start_with_windows", false),
                };
                return c.IsComplete ? c : null;
            }
            catch (Exception ex)
            {
                Log.Error("Failed to read config: " + ex.Message);
                return null;
            }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppInfo.Dir);
                var d = new Dictionary<string, object>(raw)
                {
                    ["unlock_salt"] = UnlockSalt, ["unlock_hash"] = UnlockHash,
                    ["panic_salt"] = PanicSalt, ["panic_hash"] = PanicHash,
                    ["start_with_windows"] = StartWithWindows,
                };
                raw = d;
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, MiniJson.Serialize(d));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                // Best effort: only the current user may read the file.
                Hidden("icacls", $"\"{FilePath}\" /inheritance:r /grant:r \"{Environment.UserName}:F\"");
            }
            catch (Exception ex) { Log.Error("Failed to write config: " + ex.Message); }
        }

        public bool CheckUnlock(string pw) => PasswordHash.VerifySplit(pw, UnlockSalt, UnlockHash);
        public bool CheckPanic(string pw) => PasswordHash.VerifySplit(pw, PanicSalt, PanicHash);
        public void SetUnlock(string pw) => PasswordHash.HashSplit(pw, out UnlockSalt, out UnlockHash);
        public void SetPanic(string pw) => PasswordHash.HashSplit(pw, out PanicSalt, out PanicHash);

        public static (int code, string output) Hidden(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                };
                using (var p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(15000);
                    return (p.HasExited ? p.ExitCode : -1, o.Trim());
                }
            }
            catch (Exception ex) { return (-1, ex.Message); }
        }
    }

    /// <summary>Small rotating log file (512 KB × 3), since there is no console.</summary>
    static class Log
    {
        static readonly string FilePath = Path.Combine(AppInfo.Dir, "rdplocker.log");
        static readonly object gate = new object();

        public static void Info(string m) => Write("INFO", m);
        public static void Warn(string m) => Write("WARNING", m);
        public static void Error(string m) => Write("ERROR", m);

        static void Write(string level, string msg)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(AppInfo.Dir);
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        string b2 = FilePath + ".2", b1 = FilePath + ".1";
                        if (File.Exists(b2)) File.Delete(b2);
                        if (File.Exists(b1)) File.Move(b1, b2);
                        File.Move(FilePath, b1);
                    }
                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    /// <summary>HKCU DisableTaskMgr (no admin needed). Unlock DELETES the value = Windows default.</summary>
    static class TaskManagerSwitch
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";

        public static void SetDisabled(bool disabled)
        {
            try
            {
                if (disabled)
                    using (var k = Registry.CurrentUser.CreateSubKey(Key))
                        k.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
                else
                    using (var k = Registry.CurrentUser.OpenSubKey(Key, true))
                        k?.DeleteValue("DisableTaskMgr", false);
                Log.Info(disabled ? "Task Manager disabled" : "Task Manager restored to Windows default");
            }
            catch (Exception ex) { Log.Warn("Failed to update DisableTaskMgr: " + ex.Message); }
        }
    }

    /// <summary>Is this (RDP or console) session the active, connected one? Fail-closed.</summary>
    static class SessionState
    {
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint pid, out uint sessionId);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("wtsapi32.dll", SetLastError = true)]
        static extern bool WTSQuerySessionInformation(IntPtr server, uint sessionId, int infoClass, out IntPtr buffer, out uint bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr memory);

        const int WTSConnectState = 8;
        const int WTSActive = 0;

        public static uint? CurrentSessionId()
        {
            try { return ProcessIdToSessionId(GetCurrentProcessId(), out uint id) ? id : (uint?)null; }
            catch (Exception ex) { Log.Warn("Could not resolve session id: " + ex.Message); return null; }
        }

        /// <summary>True only when the connect state is WTSActive. Any error → false (lock).</summary>
        public static bool IsActive(uint sessionId)
        {
            IntPtr buf = IntPtr.Zero;
            try
            {
                if (!WTSQuerySessionInformation(IntPtr.Zero, sessionId, WTSConnectState, out buf, out uint bytes) || bytes < 4)
                    return false;
                return Marshal.ReadInt32(buf) == WTSActive;
            }
            catch (Exception ex)
            {
                Log.Warn("WTSQuerySessionInformation failed (failing closed -> lock): " + ex.Message);
                return false;
            }
            finally
            {
                if (buf != IntPtr.Zero) try { WTSFreeMemory(buf); } catch { }
            }
        }
    }

    /// <summary>"At log on" scheduled task (starts right at sign-in, highest privileges),
    /// falling back to the HKCU Run key. Same names as the Python version, so it replaces it.</summary>
    static class Startup
    {
        const string TaskName = "RDPLocker";
        const string RunValue = "RDPLocker";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static string Exe => Application.ExecutablePath;

        public static bool TaskExists() => LockerConfig.Hidden("schtasks", $"/query /tn \"{TaskName}\"").code == 0;

        static bool RunKeyExists()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue(RunValue) != null; }
            catch { return false; }
        }

        public static bool IsEnabled() => TaskExists() || RunKeyExists();

        static void SetRunKey(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunValue, "\"" + Exe + "\"", RegistryValueKind.String);
                    else k.DeleteValue(RunValue, false);
                }
            }
            catch (Exception ex) { Log.Warn("Run key update failed: " + ex.Message); }
        }

        static bool CreateTask()
        {
            string user = (Environment.UserDomainName + "\\" + Environment.UserName).Trim('\\');
            string esc(string s) => SecurityElement.Escape(s ?? "");
            string xml =
$@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{esc(user)}</UserId></LogonTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>{esc(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>4</Priority>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context=""Author""><Exec><Command>{esc(Exe)}</Command><WorkingDirectory>{esc(Path.GetDirectoryName(Exe))}</WorkingDirectory></Exec></Actions>
</Task>
";
            string tmp = Path.Combine(Path.GetTempPath(), "rdplocker_task_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);   // UTF-16 with BOM, as schtasks expects
                var r = LockerConfig.Hidden("schtasks", $"/create /tn \"{TaskName}\" /xml \"{tmp}\" /f");
                if (r.code != 0) { Log.Warn("Could not create startup task: " + r.output); return false; }
                return true;
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static void Set(bool enabled)
        {
            try
            {
                if (!enabled)
                {
                    if (TaskExists()) LockerConfig.Hidden("schtasks", $"/delete /tn \"{TaskName}\" /f");
                    SetRunKey(false);
                    Log.Info("Start with Windows disabled.");
                    return;
                }
                if (CreateTask())
                {
                    SetRunKey(false);   // avoid a second, delayed start from the Run key
                    Log.Info("Start with Windows enabled via Task Scheduler (At log on).");
                }
                else
                {
                    SetRunKey(true);
                    try
                    {
                        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize"))
                            k.SetValue("StartupDelayInMSec", 0, RegistryValueKind.DWord);
                    }
                    catch { }
                    Log.Info("Start with Windows enabled via Run key (fallback).");
                }
            }
            catch (Exception ex) { Log.Warn("Could not update startup entry: " + ex.Message); }
        }
    }

    /// <summary>After an unexpected crash, start a fresh copy so the session is locked again.</summary>
    static class CrashRestart
    {
        const string EnvVar = "RDPLOCKER_RESTARTS";
        const int MaxRestarts = 3;
        const double ResetAfterSec = 600;
        static readonly DateTime started = DateTime.UtcNow;

        public static bool IsRestart => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(EnvVar));

        public static void Relaunch()
        {
            try
            {
                int.TryParse(Environment.GetEnvironmentVariable(EnvVar) ?? "0", out int n);
                if ((DateTime.UtcNow - started).TotalSeconds > ResetAfterSec) n = 0;
                if (n >= MaxRestarts) { Log.Error($"Crashed {n} times in a row -- NOT restarting."); return; }
                var psi = new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = false };
                psi.EnvironmentVariables[EnvVar] = (n + 1).ToString();
                Process.Start(psi)?.Dispose();
                Log.Info($"Restarting after crash (attempt {n + 1}).");
            }
            catch (Exception ex) { Log.Error("Auto-restart failed: " + ex.Message); }
        }
    }
}
