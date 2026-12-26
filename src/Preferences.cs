using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;

// Use named keys so reordering the tray menu won't change saved bindings.
sealed class Preferences
{
    public readonly int[] Bindings = { 1, 2, 0 };

    public static string FileName
    {
        get
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GalPen", "settings.ini");
        }
    }

    public static Preferences Load(string file)
    {
        var result = new Preferences();
        if (!File.Exists(file)) return result;
        foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
        {
            int split = line.IndexOf('=');
            if (split <= 0) continue;
            string key = line.Substring(0, split);
            string value = line.Substring(split + 1);
            for (int i = 0; i < GalPen.source.Length; i++)
            {
                if (key != GalPen.source[i].ToString()) continue;
                for (int j = 0; j < GalPen.choices.Length; j++)
                    if (value == GalPen.choices[j].ToString()) result.Bindings[i] = j;
            }
        }
        return result;
    }

    public void Save(string file)
    {
        var lines = new List<string>();
        for (int i = 0; i < Bindings.Length; i++)
            lines.Add(GalPen.source[i] + "=" + GalPen.choices[Bindings[i]]);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string pending = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(pending, lines, Encoding.UTF8);
            if (File.Exists(file)) File.Replace(pending, file, null);
            else File.Move(pending, file);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
        }
    }

    public static bool Test()
    {
        string path = Path.Combine(Path.GetTempPath(), "GalPen-" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            var sample = new Preferences();
            sample.Bindings[0] = 8;
            sample.Bindings[1] = 9;
            sample.Bindings[2] = 6;
            sample.Save(path);
            var loaded = Load(path);
            if (loaded.Bindings[0] != 8 || loaded.Bindings[1] != 9 || loaded.Bindings[2] != 6) return false;
            sample.Bindings[2] = 0;
            sample.Save(path);
            if (Load(path).Bindings[2] != 0) return false;
            File.WriteAllText(path, "Tab=invalid");
            return Load(path).Bindings[2] == 0;
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
