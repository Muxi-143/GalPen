using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;

sealed class GameEntry
{
    // Built-ins use a process name. User selections require the full path.
    public readonly string Title;
    public readonly string Id;
    public readonly bool BuiltIn;
    public bool Enabled = true;

    public GameEntry(string title, string id, bool builtIn)
    {
        Title = title;
        Id = id;
        BuiltIn = builtIn;
    }

    public override string ToString()
    {
        return BuiltIn ? Title + "    ·    " + Id + ".exe" : Id;
    }
}

sealed class GameList : List<GameEntry>
{
    public GameList()
    {
        Add(new GameEntry("星光咖啡馆与死神之蝶", "CafeStella", true));
        Add(new GameEntry("千恋＊万花", "SenrenBanka", true));
        Add(new GameEntry("ATRI -My Dear Moments-", "ATRI-MyDearMoments-", true));
    }

    public int Include(string path)
    {
        if (String.IsNullOrWhiteSpace(path) || path.Length < 7 || path[1] != ':' ||
            path[2] != Path.DirectorySeparatorChar || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
            !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return -1;
        string name = Path.GetFileNameWithoutExtension(path);
        int index = FindIndex(g => String.Equals(g.Id, g.BuiltIn ? name : path, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            this[index].Enabled = true;
            return index;
        }
        Add(new GameEntry(name, path, false));
        return Count - 1;
    }

    public string Match(string name, Func<string> getPath)
    {
        string path = null;
        foreach (GameEntry g in this)
        {
            if (!g.Enabled) continue;
            if (g.BuiltIn)
            {
                if (String.Equals(name, g.Id, StringComparison.OrdinalIgnoreCase)) return g.Title;
            }
            else if (String.Equals(name, g.Title, StringComparison.OrdinalIgnoreCase))
            {
                if (path == null) path = getPath();
                if (String.Equals(g.Id, path, StringComparison.OrdinalIgnoreCase)) return g.Title;
            }
        }
        return "";
    }
}
