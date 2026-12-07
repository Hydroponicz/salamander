using Godot;
using System.Collections.Generic;

namespace SnowDay;

/// <summary>
/// A developer menu for trying out shovels, upgrades and the end-of-job flow without earning
/// tips the slow way. Opened with F1, or by clicking both sticks on a controller (debug builds
/// only). It's one list: d-pad / stick to move, A to use an item, B to close.
/// <para>
/// "Sandbox save" is on by default: while it's on, nothing here (or anything you buy) touches
/// your real save. Turning it off reloads your real progress.
/// </para>
/// </summary>
public partial class DebugMenu : Control
{
	public Player Player;
	public SnowField Field;
	public System.Action NewSnowfall;

	/// <summary>Raised when the player closes the menu.</summary>
	public event System.Action Closed;

	VBoxContainer _list;
	Label _status, _note;
	Tween _noteTween;
	readonly List<(Button button, System.Func<string> text)> _items = new();

	static readonly Color Ink = Hud.Ink;
	static readonly Color Accent = Hud.Accent;
	static readonly Color Muted = new(0.97f, 0.97f, 1f, 0.62f);

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Ignore;

		var dim = new ColorRect { Color = new Color(0.03f, 0.05f, 0.08f, 0.5f), MouseFilter = MouseFilterEnum.Stop };
		dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(dim);
		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(center);

		var panel = new PanelContainer();
		var style = Hud.Rounded(new Color(0.07f, 0.08f, 0.1f, 0.96f), 18, 24);
		style.SetBorderWidthAll(2);
		style.BorderColor = new Color(0.55f, 0.85f, 0.65f, 0.7f);
		panel.AddThemeStyleboxOverride("panel", style);
		center.AddChild(panel);
		var box = new VBoxContainer { CustomMinimumSize = new Vector2(620, 0) };
		box.AddThemeConstantOverride("separation", 10);
		panel.AddChild(box);

		box.AddChild(Hud.MakeLabel("Debug", 32, new Color(0.65f, 0.95f, 0.75f)));
		_status = Hud.MakeLabel("", 15, Muted);
		_status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		box.AddChild(_status);

		var scroll = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(620, 560),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			FollowFocus = true,
		};
		box.AddChild(scroll);
		_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_list.AddThemeConstantOverride("separation", 6);
		scroll.AddChild(_list);

		_note = Hud.MakeLabel("", 16, Accent);
		_note.Modulate = new Color(1, 1, 1, 0);
		box.AddChild(_note);
		box.AddChild(Hud.MakeLabel("F1 / click both sticks / B to close", 14, Muted));

		BuildItems();
		Progress.Changed += Refresh;
	}

	public override void _ExitTree() => Progress.Changed -= Refresh;

	void BuildItems()
	{
		Section("Tips");
		Item(() => "+ $100", () => { Progress.Earn(100); Note("+$100"); });
		Item(() => "+ $1,000", () => { Progress.Earn(1000); Note("+$1,000"); });
		Item(() => "Set tips to $0", () => { Progress.DebugSetMoney(0); Note("Wallet emptied."); });

		Section("Shovels");
		foreach (var s in Gear.Shovels)
		{
			var spec = s;
			Item(() => (Progress.Equipped == spec.Id ? "▶ " : "    ") + spec.Name
				+ (Progress.Owns(spec.Id) ? "" : $"   (not owned, ${spec.Price})"),
				() => { Progress.DebugGrant(spec.Id); Note($"Using the {spec.Name}."); });
		}
		Item(() => "Own every shovel", () => { foreach (var s in Gear.Shovels) Progress.DebugGrantOnly(s.Id); Note("The garage is full."); });

		Section("Upgrades   (press to step through the levels)");
		foreach (var u in Gear.Upgrades)
		{
			var up = u;
			Item(() =>
			{
				int l = Progress.Level(up.Id);
				return $"{up.Name}   {new string('●', l)}{new string('○', up.MaxLevel - l)}";
			}, () =>
			{
				int next = (Progress.Level(up.Id) + 1) % (up.MaxLevel + 1);
				Progress.DebugSetLevel(up.Id, next);
				Note($"{up.Name}: level {next} of {up.MaxLevel}.");
			});
		}
		Item(() => "Max every upgrade", () => { foreach (var u in Gear.Upgrades) Progress.DebugSetLevel(u.Id, u.MaxLevel); Note("Everything maxed."); });
		Item(() => "Remove every upgrade", () => { foreach (var u in Gear.Upgrades) Progress.DebugSetLevel(u.Id, 0); Note("Back to basics."); });

		Section("Snow");
		Item(() => "Fill the scoop", () => { Player.Shovel.DebugLoad(Player.Shovel.Capacity); Note("Scoop full."); });
		Item(() => "Empty the scoop", () => { Player.Shovel.DebugLoad(0f); Note("Scoop empty."); });
		Item(() => "Clear the whole job (pays the tips)", () => { Field.DebugClearGoal(); Note("All clear: close the menu to collect."); });
		Item(() => "New snowfall", () => { NewSnowfall?.Invoke(); Note("Fresh snow."); });

		Section("Save");
		Item(() => Progress.Sandbox ? "Sandbox save: ON   (your real save is safe)" : "Sandbox save: OFF   (changes go to your real save)",
			() =>
			{
				Progress.SetSandbox(!Progress.Sandbox);
				Note(Progress.Sandbox ? "Sandbox on: starting from your current progress." : "Sandbox off: your real progress is back.");
			});
		Item(() => "Reset all progress" + (Progress.Sandbox ? " (sandbox)" : "  (REAL SAVE!)"),
			() => { Progress.DebugReset(0); Progress.Save(); Note("Progress reset."); });

		var close = Item(() => "Close", () => Closed?.Invoke());
		close.AddThemeColorOverride("font_color", Accent);

		// Simple up/down chain that wraps, so a controller never gets stuck.
		for (int i = 0; i < _items.Count; i++)
		{
			var b = _items[i].button;
			var prev = _items[(i + _items.Count - 1) % _items.Count].button;
			var next = _items[(i + 1) % _items.Count].button;
			b.FocusNeighborTop = b.GetPathTo(prev);
			b.FocusNeighborBottom = b.GetPathTo(next);
			b.FocusNeighborLeft = b.GetPathTo(b);
			b.FocusNeighborRight = b.GetPathTo(b);
			b.FocusPrevious = b.GetPathTo(prev);
			b.FocusNext = b.GetPathTo(next);
		}
	}

	void Section(string title)
	{
		var l = Hud.MakeLabel(title, 17, Accent);
		if (_list.GetChildCount() > 0) _list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
		_list.AddChild(l);
	}

	Button Item(System.Func<string> text, System.Action action)
	{
		var b = new Button
		{
			Text = text(),
			Alignment = HorizontalAlignment.Left,
			CustomMinimumSize = new Vector2(0, 36),
		};
		var normal = Hud.Rounded(new Color(1, 1, 1, 0.06f), 8, 8);
		normal.ContentMarginLeft = 14;
		var hover = Hud.Rounded(new Color(1, 1, 1, 0.12f), 8, 8);
		hover.ContentMarginLeft = 14;
		var focus = Hud.Rounded(new Color(0.55f, 0.85f, 0.65f, 0.22f), 8, 8);
		focus.ContentMarginLeft = 14;
		focus.SetBorderWidthAll(2);
		focus.BorderColor = new Color(0.65f, 0.95f, 0.75f);
		b.AddThemeStyleboxOverride("normal", normal);
		b.AddThemeStyleboxOverride("hover", hover);
		b.AddThemeStyleboxOverride("pressed", focus);
		b.AddThemeStyleboxOverride("focus", focus);
		foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
			b.AddThemeColorOverride(c, Ink);
		b.AddThemeFontSizeOverride("font_size", 17);
		b.Pressed += () => { action(); Refresh(); };
		_list.AddChild(b);
		_items.Add((b, text));
		return b;
	}

	void Refresh()
	{
		if (_status == null) return;
		foreach (var (button, text) in _items) button.Text = text();
		_status.Text = $"Tips ${Progress.Money}   ·   Shovel: {Player?.Shovel.Spec.Name}   ·   "
			+ (Progress.Sandbox ? "Sandbox save (real save untouched)" : "Using your REAL save");
	}

	bool _openedBefore;

	public void Open()
	{
		// The first time the menu opens, switch to the sandbox so testing can't spoil a real save.
		if (!_openedBefore)
		{
			_openedBefore = true;
			Progress.SetSandbox(true);
		}
		Visible = true;
		Refresh();
		_items[0].button.CallDeferred(Control.MethodName.GrabFocus);
	}

	void Note(string text)
	{
		_note.Text = text;
		_noteTween?.Kill();
		_note.Modulate = Colors.White;
		_noteTween = CreateTween();
		_noteTween.TweenInterval(2.0);
		_noteTween.TweenProperty(_note, "modulate:a", 0.0f, 0.6);
	}
}
