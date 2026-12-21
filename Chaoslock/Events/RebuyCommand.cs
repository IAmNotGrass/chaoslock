using System.Globalization;

namespace Chaoslock.Events;

internal static class RebuyCommand {
	// The stock shop sends a signed item token and a sell-queue flag.
	// Only accept the single-item form. Leave normal purchases, queue edits
	// and bulk build commands to the game.
	internal static bool TryGetOwnedItem(string[] args, out uint token) {
		token = 0;
		if (args is not ["quickbuy", "add", var raw, var index, "true", "1"] ||
			!int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out _) ||
			!int.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int id) || id == 0)
			return false;
		token = unchecked((uint)id);
		return true;
	}
}
