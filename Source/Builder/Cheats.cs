namespace FreeBuildIVA.Builder
{
	// The switches of this mod in the game's own Difficulty Options, one set for each save. FreeBuildEVA has its own in the same tab.
	// The game finds this class by itself, and saves every public field of it under the name of the class: never rename either.
	public class FreeBuildIvaOptions : GameParameters.CustomParameterNode
	{
		public override string Title { get { return "FreeBuildIVA"; } }
		public override string DisplaySection { get { return "FreeBuild"; } }
		public override string Section { get { return "FreeBuild"; } }
		public override int SectionOrder { get { return 1; } }
		public override GameParameters.GameMode GameMode { get { return GameParameters.GameMode.ANY; } }
		public override bool HasPresets { get { return false; } }

		[GameParameters.CustomParameterUI("Instabuild and Bankroll buttons", toolTip = "For testing: build for free, or at once. Switch this off to take the buttons away.")]
		public bool cheatButtons = true;

		// what the buttons were last set to
		public bool instabuild = false;
		public bool bankroll = false;
	}

	// For trying things out in flight, like in FreeBuildEVA: everything is finished at once, or materials don't matter
	public static class Cheats
	{
		static FreeBuildIvaOptions Options
		{
			get
			{
				if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Parameters == null) return null;
				if (!GameParameters.ParameterTypes.Contains(typeof(FreeBuildIvaOptions))) return null; // asking for one that the game doesn't know is an error
				return HighLogic.CurrentGame.Parameters.CustomParams<FreeBuildIvaOptions>();
			}
		}

		public static bool AreAllowed { get { FreeBuildIvaOptions options = Options; return options != null && options.cheatButtons; } }

		// The Difficulty Options were closed. With the buttons gone both are off for good, so that bringing the buttons back
		// later doesn't quietly switch them on again.
		public static void Forget()
		{
			FreeBuildIvaOptions options = Options;
			if (options != null && !options.cheatButtons) options.instabuild = options.bankroll = false;
		}

		public static bool IsInstant
		{
			get { FreeBuildIvaOptions options = Options; return options != null && options.cheatButtons && options.instabuild; }
			set { if (AreAllowed) Options.instabuild = value; }
		}

		public static bool IsPaidFor
		{
			get { FreeBuildIvaOptions options = Options; return options != null && options.cheatButtons && options.bankroll; }
			set { if (AreAllowed) Options.bankroll = value; }
		}
	}
}
