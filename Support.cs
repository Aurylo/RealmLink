using System;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RealmLink
{
    internal class Problem : Exception
    {
        internal readonly string German, English;
        internal Problem(string german, string english) : base(english) { German = german; English = english; }
        internal string Local(bool de) { return de ? German : English; }

        internal static Problem Explain(Exception e)
        {
            if (e is Problem) return (Problem)e;
            if (e is UnauthorizedAccessException)
                return new Problem("Der Zugriff wurde verweigert. Prüfe die Ordnerrechte.",
                                   "Access denied. Check the folder permissions.");
            if (e is IOException)
                return new Problem("Eine Datei fehlt oder ist gesperrt. Schließe Battle.net und prüfe den Ordner.",
                                   "A file is missing or locked. Exit Battle.net and check the folder.");
            return new Problem("Prüfung fehlgeschlagen. Prüfe den Spielordner und versuche es erneut.",
                               "Check failed. Verify the game folder and try again.");
        }
    }

    internal sealed class Pending : Problem
    {
        internal Pending() : base("Warte, bis alle Updates abgeschlossen sind. Wähle dann im Battle.net-Menü „Verlassen“.",
                                  "Wait for any updates to finish, then choose Exit from the Battle.net menu.") {}
    }

    internal static class Paths
    {
        internal static readonly string AgentDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Battle.net", "Agent");
        internal static readonly string Database = Path.Combine(AgentDir, "product.db");
        internal static readonly string Backups = GetBackupDirectory();
        private static string GetBackupDirectory()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#if STORE
            // Use the physical package path so Explorer sees the same checkpoints.
            uint size = 0;
            int status = GetCurrentPackageFamilyName(ref size, null);
            if (status == 122 && size > 1 && size < 256)
            {
                var name = new System.Text.StringBuilder((int)size);
                if (GetCurrentPackageFamilyName(ref size, name) != 0) throw new IOException();
                return Path.Combine(local, "Packages", name.ToString(), "LocalState", "Backups");
            }
            if (status != 15700) throw new IOException();
#endif
            return Path.Combine(local, "RealmLink", "Backups");
        }
#if STORE
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetCurrentPackageFamilyName(ref uint length, System.Text.StringBuilder name);
#endif
        private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        private static readonly Regex DeviceName = new Regex(
            @"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly char[] InvalidName = Path.GetInvalidFileNameChars();

        internal static bool IsLocal(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.Length < 3 || path[1] != ':' || path[2] != '\\' ||
                path[0] > 127 || !Char.IsLetter(path[0])) return false;
            string tail = path.Substring(3).TrimEnd('\\');
            if (tail.Length != 0)
                foreach (string part in tail.Split('\\'))
                    if (part.Length == 0 || part.IndexOfAny(InvalidName) >= 0 || DeviceName.IsMatch(part) ||
                        part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal))
                        return false;
            try { return new DriveInfo(path.Substring(0, 3)).DriveType == DriveType.Fixed; }
            catch (Exception) { return false; }
        }

        // Check each parent before querying its children. A junction on a fixed drive
        // can redirect even a simple existence check to a remote share.
        internal static FileAttributes RequireLocal(string path)
        {
            if (!IsLocal(path)) throw new Problem("Wähle einen Ordner auf einem lokalen Laufwerk.",
                                                   "Select a folder on a local disk.");
            int length = Math.Max(3, path.TrimEnd('\\').Length);
            int end = 3;
            while (true)
            {
                var attributes = File.GetAttributes(path.Substring(0, end));
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new Problem("Wähle den ursprünglichen Pfad ohne Umleitungen.",
                                      "Choose the original path without links or junctions.");
                if (end == length) return attributes;
                if ((attributes & FileAttributes.Directory) == 0) throw new DirectoryNotFoundException();
                int separator = path.IndexOf('\\', end == 3 ? 3 : end + 1);
                end = separator < 0 || separator > length ? length : separator;
            }
        }

        private static bool IsRegular(string path, bool directory)
        {
            try { return ((RequireLocal(path) & FileAttributes.Directory) != 0) == directory; }
            catch (Problem) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (ArgumentException) { return false; }
        }

        internal static bool IsRegularFile(string path) { return IsRegular(path, false); }
        internal static bool IsRegularDirectory(string path) { return IsRegular(path, true); }

        internal static byte[] Load(string path)
        {
            RequireLocal(path);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return Read(stream);
        }

        internal static byte[] Read(Stream stream)
        {
            if (stream.Length < 1 || stream.Length > 16 * 1024 * 1024) throw new InvalidDataException();
            byte[] data = new byte[stream.Length];
            int pos = 0;
            while (pos < data.Length)
            {
                int count = stream.Read(data, pos, data.Length - pos);
                if (count < 1) throw new EndOfStreamException();
                pos += count;
            }
            if (stream.Length != data.Length) throw new IOException();
            return data;
        }

        internal static IEnumerable<string> Locations()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                try
                {
                    using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var list = machine.OpenSubKey(Uninstall))
                    {
                        if (list == null) continue;
                        foreach (string name in list.GetSubKeyNames())
                        using (var entry = list.OpenSubKey(name))
                        {
                            if (entry == null) continue;
                            string publisher = entry.GetValue("Publisher") as string ?? "";
                            if (name == "Battle.net" ||
                                (publisher.IndexOf("Blizzard", StringComparison.OrdinalIgnoreCase) < 0 &&
                                 publisher.IndexOf("Activision", StringComparison.OrdinalIgnoreCase) < 0)) continue;
                            string location = entry.GetValue("InstallLocation") as string;
                            if (IsLocal(location)) paths.Add(location);
                        }
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
            return paths;
        }

        internal static void EnsureLocalDirectory(string path)
        {
            if (!IsLocal(path)) throw new IOException();
            string current = path.Substring(0, 3);
            RequireLocal(current);
            foreach (string part in path.Substring(3).TrimEnd('\\').Split('\\'))
            {
                current = Path.Combine(current, part);
                try { RequireLocal(current); }
                catch (FileNotFoundException) { Directory.CreateDirectory(current); }
                catch (DirectoryNotFoundException) { Directory.CreateDirectory(current); }
                if ((RequireLocal(current) & FileAttributes.Directory) == 0) throw new IOException();
            }
        }

        internal static bool Busy()
        {
            foreach (string name in new[] { "Battle.net", "Battle.net Launcher", "Agent", "AgentHelper" })
            {
                var processes = Process.GetProcessesByName(name);
                try
                {
                    foreach (var process in processes)
                    {
                        if (!name.StartsWith("Agent", StringComparison.Ordinal)) return true;
                        try
                        {
                            if (process.MainModule.FileName.StartsWith(AgentDir + "\\", StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                        catch (Win32Exception) { return true; }
                        catch (InvalidOperationException) { return true; }
                    }
                }
                finally { foreach (var process in processes) process.Dispose(); }
            }
            return false;
        }
    }
}
