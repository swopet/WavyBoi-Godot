using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Finds the command-line programs the video nodes run (ffmpeg, FFglitch) and, when they're missing,
/// asks the user where they are. A folder the user picks is remembered per machine in
/// user://external_tools.cfg. Lookup order: that folder, then an environment variable, then PATH.
/// </summary>
public static class ExternalTools
{
	public sealed class ToolSet
	{
		public string Key;         // config key and identity
		public string Name;        // shown to the user
		public string[] Programs;  // all must be in one folder
		public string EnvVar;
		public string Hint;        // where to get it
	}

	public static readonly ToolSet Ffmpeg = new()
	{
		Key = "ffmpeg_dir",
		Name = "FFmpeg",
		Programs = ["ffmpeg", "ffprobe"],
		EnvVar = "FFMPEG_DIR",
		Hint = "Get it from ffmpeg.org (or: winget install Gyan.FFmpeg), then choose its bin folder.",
	};

	public static readonly ToolSet Ffglitch = new()
	{
		Key = "ffglitch_dir",
		Name = "FFglitch",
		Programs = ["ffgac", "ffedit"],
		EnvVar = "FFGLITCH_DIR",
		Hint = "Get it from ffglitch.org, then choose the folder with ffgac and ffedit.",
	};

	/// <summary>Use the system's folder picker (off: Godot's own, e.g. for scripted tests).</summary>
	public static bool UseNativeDialogs = true;

	private const string ConfigPath = "user://external_tools.cfg";
	private const string Section = "paths";

	private sealed class Request
	{
		public Node Context;
		public Action OnReady;
		public Action OnCancel;
	}

	// Nodes waiting on a dialog that's already open, per tool set
	private static readonly Dictionary<string, List<Request>> waiting = new();

	private static string Exe(string program) => OS.GetName() == "Windows" ? program + ".exe" : program;

	private static bool FolderHas(string dir, ToolSet set) =>
		!string.IsNullOrWhiteSpace(dir) && set.Programs.All(p => System.IO.File.Exists(System.IO.Path.Combine(dir, Exe(p))));

	private static string SavedFolder(ToolSet set)
	{
		var config = new ConfigFile();
		return config.Load(ConfigPath) == Error.Ok ? (string)config.GetValue(Section, set.Key, "") : "";
	}

	private static void SaveFolder(ToolSet set, string dir)
	{
		var config = new ConfigFile();
		config.Load(ConfigPath); // keep the other entries; a missing file is fine
		config.SetValue(Section, set.Key, dir);
		config.Save(ConfigPath);
	}

	private static string FindOnPath(ToolSet set)
	{
		char separator = OS.GetName() == "Windows" ? ';' : ':';
		foreach (string entry in (System.Environment.GetEnvironmentVariable("PATH") ?? "").Split(separator))
		{
			string dir = entry.Trim().Trim('"');
			if (FolderHas(dir, set)) return dir;
		}
		return null;
	}

	/// <summary>The folder holding a tool set, or null if it can't be found.</summary>
	public static string Folder(ToolSet set)
	{
		string saved = SavedFolder(set);
		if (FolderHas(saved, set)) return saved;
		string env = System.Environment.GetEnvironmentVariable(set.EnvVar);
		if (FolderHas(env, set)) return env;
		return FindOnPath(set);
	}

	/// <summary>Full path of one program from a set (falls back to the bare name, for PATH lookup).</summary>
	public static string PathOf(ToolSet set, string program)
	{
		string dir = Folder(set);
		return dir == null ? program : System.IO.Path.Combine(dir, Exe(program));
	}

	/// <summary>
	/// Call onReady once the tool set is available: right away if it's found, otherwise after the user
	/// locates it. onCancel runs if they cancel instead. Several requests for one set share a dialog.
	/// </summary>
	public static void Require(Node context, ToolSet set, Action onReady, Action onCancel)
	{
		if (Folder(set) != null)
		{
			onReady();
			return;
		}
		var request = new Request { Context = context, OnReady = onReady, OnCancel = onCancel };
		if (waiting.TryGetValue(set.Key, out var list))
		{
			list.Add(request); // a dialog is already asking
			return;
		}
		waiting[set.Key] = [request];
		Ask(context, set, null);
	}

	private static void Finish(ToolSet set, bool ready)
	{
		if (!waiting.Remove(set.Key, out var list)) return;
		foreach (var request in list)
		{
			if (!GodotObject.IsInstanceValid(request.Context)) continue; // the node went away meanwhile
			if (ready) request.OnReady();
			else request.OnCancel();
		}
	}

	private static void Ask(Node context, ToolSet set, string problem)
	{
		var tree = context.GetTree();
		var programs = string.Join(" and ", set.Programs.Select(Exe));
		var dialog = new ConfirmationDialog
		{
			Title = $"{set.Name} not found",
			DialogText = (problem != null ? problem + "\n\n" : "")
				+ $"This node needs {set.Name} ({programs}), which wasn't found on this computer.\n"
				+ set.Hint + "\n\n"
				+ "Locate the folder, or cancel to remove the node.",
			OkButtonText = "Locate…",
			CancelButtonText = "Cancel",
			Exclusive = true,
		};
		dialog.Confirmed += () => Locate(tree, set);
		dialog.Canceled += () => Finish(set, ready: false);
		dialog.VisibilityChanged += () =>
		{
			if (dialog.Visible) return;
			dialog.QueueFree();
		};
		tree.Root.AddChild(dialog);
		dialog.PopupCentered();
	}

	private static void Locate(SceneTree tree, ToolSet set)
	{
		var picker = new FileDialog
		{
			Title = $"Folder with {string.Join(" and ", set.Programs.Select(Exe))}",
			FileMode = FileDialog.FileModeEnum.OpenDir,
			Access = FileDialog.AccessEnum.Filesystem,
			UseNativeDialog = UseNativeDialogs,
		};
		picker.DirSelected += dir =>
		{
			// Close the picker before anything else opens a dialog (only one can be exclusive)
			picker.Hide();
			picker.QueueFree();
			Callable.From(() =>
			{
				if (FolderHas(dir, set))
				{
					SaveFolder(set, dir);
					Finish(set, ready: true); // may ask for the next tool set
				}
				else
				{
					var missing = set.Programs.Where(p => !System.IO.File.Exists(System.IO.Path.Combine(dir, Exe(p)))).Select(Exe);
					Ask(tree.Root, set, $"{dir} doesn't contain {string.Join(" or ", missing)}.");
				}
			}).CallDeferred();
		};
		// Closing the folder picker without choosing goes back to the question
		picker.Canceled += () =>
		{
			picker.QueueFree();
			Callable.From(() => Ask(tree.Root, set, null)).CallDeferred();
		};
		tree.Root.AddChild(picker);
		picker.PopupCentered(new Vector2I(800, 500));
	}
}
