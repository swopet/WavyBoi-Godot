using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Recently opened files, kept per kind ("video", "image_sequence", "scene", ...) in
/// user://recent_files.json, most recent first. AddMenu puts a "Recent" drop-down next to an
/// Open button.
/// </summary>
public static class RecentFiles
{
	public const int MaxPerKind = 12;
	public const string Video = "video", ImageSequence = "image_sequence", Scene = "scene";
	private const string StorePath = "user://recent_files.json";

	private static Godot.Collections.Dictionary store;

	/// <summary>Where the list is kept (tests point it elsewhere).</summary>
	public static string PathOverride;

	private static string FilePath => PathOverride ?? StorePath;

	private static Godot.Collections.Dictionary Store()
	{
		if (store != null) return store;
		store = new Godot.Collections.Dictionary();
		if (FileAccess.FileExists(FilePath))
		{
			var parsed = Json.ParseString(FileAccess.GetFileAsString(FilePath));
			if (parsed.VariantType == Variant.Type.Dictionary) store = (Godot.Collections.Dictionary)parsed;
		}
		return store;
	}

	/// <summary>Forget the cached list so it's read from disk again (for tests).</summary>
	public static void Reload() => store = null;

	/// <summary>The recent files of a kind, most recent first (including ones that no longer exist).</summary>
	public static List<string> Get(string kind)
	{
		var s = Store();
		if (!s.ContainsKey(kind) || s[kind].VariantType != Variant.Type.Array) return new List<string>();
		return ((Godot.Collections.Array)s[kind]).Select(v => (string)v).Where(v => !string.IsNullOrEmpty(v)).ToList();
	}

	/// <summary>Put a file at the top of its kind's list.</summary>
	public static void Add(string kind, string file)
	{
		if (string.IsNullOrEmpty(file)) return;
		var list = Get(kind);
		list.RemoveAll(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase));
		list.Insert(0, file);
		if (list.Count > MaxPerKind) list.RemoveRange(MaxPerKind, list.Count - MaxPerKind);
		Save(kind, list);
	}

	public static void Clear(string kind) => Save(kind, new List<string>());

	private static void Save(string kind, List<string> list)
	{
		var array = new Godot.Collections.Array();
		foreach (var f in list) array.Add(f);
		Store()[kind] = array;
		using var file = FileAccess.Open(FilePath, FileAccess.ModeFlags.Write);
		file?.StoreString(Json.Stringify(Store(), "\t"));
	}

	/// <summary>
	/// A "Recent" drop-down listing the kind's files (missing ones greyed out, with a Clear
	/// item); picking one calls onPick with its path. The list is read each time it opens.
	/// </summary>
	public static MenuButton AddMenu(Container row, string kind, Action<string> onPick)
	{
		var button = new MenuButton { Text = "Recent", Flat = false, TooltipText = "Open a recently used file" };
		var popup = button.GetPopup();
		var files = new List<string>();
		button.AboutToPopup += () =>
		{
			popup.Clear();
			files = Get(kind);
			foreach (var f in files)
			{
				popup.AddItem(f.GetFile());
				int index = popup.ItemCount - 1;
				popup.SetItemTooltip(index, f);
				if (!FileAccess.FileExists(f) && !DirAccess.DirExistsAbsolute(f))
				{
					popup.SetItemText(index, $"{f.GetFile()} (missing)");
					popup.SetItemDisabled(index, true);
				}
			}
			if (files.Count == 0)
			{
				popup.AddItem("(none yet)");
				popup.SetItemDisabled(0, true);
			}
			else
			{
				popup.AddSeparator();
				popup.AddItem("Clear List");
			}
		};
		popup.IndexPressed += index =>
		{
			if (index < files.Count) onPick(files[(int)index]);
			else if (files.Count > 0) Clear(kind);
		};
		row.AddChild(button);
		return button;
	}
}
