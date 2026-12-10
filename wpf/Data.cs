// Data layer: JSON files compatible with the Electron edition (same schema, same data/ layout)
// - atomic writes (tmp + File.Replace fallback Move)
// - daily rolling backup (data/backup/yyyy-MM-dd/, keep 3 days)
// - self-heal from the newest good backup when a file is corrupted
using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace WallpaperMemo
{
    public class Todo
    {
        public string id;
        public string title;
        public string noteId;        // may be null
        public string[] subitems;    // may be null
        public long createdAt;
        public long? remindAt;       // epoch ms, null = none
        public long? remindFiredAt;
        public long? doneAt;
        public string status;        // "pending" | "done"
        public bool pin;
        public string repeat;        // "" | daily | weekly | weekdays (null = none)
        public long? deletedAt;      // soft delete for trash
    }

    public class Rule
    {
        public string id;
        public string title;
        public string[] keywords;
        public string[] items;       // checklist carried along
        public bool enabled;
    }

    public class Settings
    {
        public double opacity = 1;
        public string mode = "normal";       // normal | wallpaper
        public string petSkin = "cream";
        public string petMode = "reminder-only";
        public int[] remindRegion;           // x,y,w,h
    }

    public class RecoveryEvent
    {
        public string file;
        public string day;
        public long ts;
    }

    public static class Store
    {
        public static readonly string DataDir =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        public static readonly List<RecoveryEvent> Recovery = new List<RecoveryEvent>();

        static Store()
        {
            if (!Directory.Exists(DataDir)) Directory.CreateDirectory(DataDir);
        }

        static string PathOf(string name) { return Path.Combine(DataDir, name); }

        public static T Read<T>(string name, T fallback)
        {
            var p = PathOf(name);
            try { return Json.Deserialize<T>(File.ReadAllText(p)); }
            catch (FileNotFoundException) { return fallback; }
            catch (DirectoryNotFoundException) { return fallback; }
            catch (Exception err)
            {
                // corrupted: try newest good backup, copy it back, record the event
                try
                {
                    var bdir = Path.Combine(DataDir, "backup");
                    if (!Directory.Exists(bdir)) return fallback;
                    var days = ListBackupDays(bdir);
                    foreach (var d in days)
                    {
                        var bp = Path.Combine(bdir, d, name);
                        if (!File.Exists(bp)) continue;
                        try
                        {
                            var good = Json.Deserialize<T>(File.ReadAllText(bp));
                            try { File.Copy(bp, p, true); } catch { }
                            lock (Recovery)
                                Recovery.Add(new RecoveryEvent { file = name, day = d, ts = Now() });
                            Console.Error.WriteLine("[data-recovery] " + name + " restored from " + d);
                            return good;
                        }
                        catch { }
                    }
                }
                catch { }
                Console.Error.WriteLine("[data] " + name + " unreadable: " + err.Message);
                return fallback;
            }
        }

        public static void Write<T>(string name, T data)
        {
            var p = PathOf(name);
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, Json.Serialize(data));
            try
            {
                if (File.Exists(p)) File.Replace(tmp, p, null);
                else File.Move(tmp, p);
            }
            catch (IOException)
            {
                // Replace can fail on locked files; fall back to delete+move
                try { File.Delete(p); } catch { }
                File.Move(tmp, p);
            }
        }

        public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

        public static string Serialize<T>(T data) { return Json.Serialize(data); }

        static List<string> ListBackupDays(string bdir)
        {
            var days = new List<string>();
            foreach (var d in Directory.GetDirectories(bdir))
            {
                var name = Path.GetFileName(d);
                if (name != null && name.Length == 10 && name[4] == '-') days.Add(name);
            }
            days.Sort(); days.Reverse(); // newest first
            return days;
        }

        // once per day: copy valid core files into data/backup/<today>/, keep 3 days
        public static void DailyBackup()
        {
            try
            {
                var bdir = Path.Combine(DataDir, "backup");
                var today = DateTime.Now.ToString("yyyy-MM-dd");
                var dayDir = Path.Combine(bdir, today);
                if (!Directory.Exists(dayDir))
                {
                    Directory.CreateDirectory(dayDir);
                    foreach (var f in new[] { "todos.json", "notes.json", "rules.json", "settings.json" })
                    {
                        var src = PathOf(f);
                        if (!File.Exists(src)) continue;
                        try { Json.Deserialize<object>(File.ReadAllText(src)); }
                        catch { continue; } // never back up a corrupt file
                        File.Copy(src, Path.Combine(dayDir, f), true);
                    }
                }
                // prune to 3 newest days
                var all = ListBackupDays(bdir);
                while (all.Count > 3)
                {
                    var old = all[all.Count - 1];
                    try { Directory.Delete(Path.Combine(bdir, old), true); } catch { }
                    all.RemoveAt(all.Count - 1);
                }
            }
            catch (Exception err) { Console.Error.WriteLine("[backup] " + err.Message); }
        }
    }
}
