using Godot;
using System.Collections.Generic;

namespace SnowDay;

/// <summary>
/// What you've earned and bought: your tips, the shovels in the garage, the one you're using and
/// your upgrades. Saved to user://save.cfg so it carries over between sessions.
/// </summary>
public static class Progress
{
	const string Path = "user://save.cfg";

	public static int Money;
	public static int TotalEarned;
	public static string Equipped = Gear.Starter;
	static readonly HashSet<string> _owned = new() { Gear.Starter };
	static readonly Dictionary<string, int> _levels = new();

	/// <summary>Raised whenever money, shovels or upgrades change.</summary>
	public static event System.Action Changed;

	const string SandboxPath = "user://debug_save.cfg";

	/// <summary>Where saves go; the debug tools point this somewhere else so tests never touch a real save.</summary>
	public static string SavePath = Path;

	/// <summary>True while progress is being saved to the debug sandbox instead of the real save.</summary>
	public static bool Sandbox => SavePath != Path;

	/// <summary>
	/// Switch the debug sandbox on (keep playing from the current progress, but save elsewhere)
	/// or off (reload the real save).
	/// </summary>
	public static void SetSandbox(bool on)
	{
		if (on == Sandbox) return;
		if (on)
		{
			SavePath = SandboxPath;
			Save();
		}
		else
		{
			SavePath = Path;
			DebugReset(0);
			Load();
		}
		Changed?.Invoke();
	}

	public static void DebugSetMoney(int money)
	{
		Money = Mathf.Max(0, money);
		Save();
		Changed?.Invoke();
	}

	/// <summary>Own a shovel without paying for it.</summary>
	public static void DebugGrantOnly(string shovelId)
	{
		_owned.Add(shovelId);
		Save();
		Changed?.Invoke();
	}

	/// <summary>Own a shovel without paying for it, and use it.</summary>
	public static void DebugGrant(string shovelId)
	{
		_owned.Add(shovelId);
		Equipped = shovelId;
		Save();
		Changed?.Invoke();
	}

	public static void DebugSetLevel(string upgradeId, int level)
	{
		var u = Gear.Upgrade(upgradeId);
		if (u == null) return;
		_levels[upgradeId] = Mathf.Clamp(level, 0, u.MaxLevel);
		Save();
		Changed?.Invoke();
	}

	public static bool Owns(string shovelId) => _owned.Contains(shovelId);
	public static int Level(string upgradeId) => _levels.TryGetValue(upgradeId, out int l) ? l : 0;

	public static void Earn(int amount)
	{
		if (amount <= 0) return;
		Money += amount;
		TotalEarned += amount;
		Save();
		Changed?.Invoke();
	}

	public static bool BuyShovel(ShovelSpec s)
	{
		if (Owns(s.Id) || Money < s.Price) return false;
		Money -= s.Price;
		_owned.Add(s.Id);
		Equipped = s.Id;
		Save();
		Changed?.Invoke();
		return true;
	}

	public static void Equip(string shovelId)
	{
		if (!Owns(shovelId) || Equipped == shovelId) return;
		Equipped = shovelId;
		Save();
		Changed?.Invoke();
	}

	/// <summary>Price of the next level of an upgrade, or -1 if it's maxed out.</summary>
	public static int NextPrice(UpgradeSpec u)
	{
		int l = Level(u.Id);
		return l < u.MaxLevel ? u.Prices[l] : -1;
	}

	public static bool BuyUpgrade(UpgradeSpec u)
	{
		int price = NextPrice(u);
		if (price < 0 || Money < price) return false;
		Money -= price;
		_levels[u.Id] = Level(u.Id) + 1;
		Save();
		Changed?.Invoke();
		return true;
	}

	public static void Load()
	{
		var cfg = new ConfigFile();
		if (cfg.Load(SavePath) != Error.Ok) return;
		Money = Mathf.Max(0, (int)cfg.GetValue("wallet", "money", 0));
		TotalEarned = Mathf.Max(0, (int)cfg.GetValue("wallet", "earned", 0));
		_owned.Clear();
		_owned.Add(Gear.Starter);
		foreach (var s in Gear.Shovels)
			if ((bool)cfg.GetValue("shovels", s.Id, false)) _owned.Add(s.Id);
		string eq = (string)cfg.GetValue("shovels", "equipped", Gear.Starter);
		Equipped = _owned.Contains(eq) ? eq : Gear.Starter;
		_levels.Clear();
		foreach (var u in Gear.Upgrades)
			_levels[u.Id] = Mathf.Clamp((int)cfg.GetValue("upgrades", u.Id, 0), 0, u.MaxLevel);
	}

	public static void Save()
	{
		var cfg = new ConfigFile();
		cfg.SetValue("wallet", "money", Money);
		cfg.SetValue("wallet", "earned", TotalEarned);
		foreach (var id in _owned) cfg.SetValue("shovels", id, true);
		cfg.SetValue("shovels", "equipped", Equipped);
		foreach (var (id, level) in _levels) cfg.SetValue("upgrades", id, level);
		cfg.Save(SavePath);
	}

	/// <summary>Debug: start from a given wallet without touching the real save.</summary>
	public static void DebugReset(int money)
	{
		Money = money;
		TotalEarned = 0;
		Equipped = Gear.Starter;
		_owned.Clear();
		_owned.Add(Gear.Starter);
		_levels.Clear();
		Changed?.Invoke();
	}
}
