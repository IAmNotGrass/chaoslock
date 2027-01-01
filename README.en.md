<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/banner-dark.png">
    <img src="docs/images/banner-light.png" alt="Chaoslock" width="560">
  </picture>
</p>

<p align="center"><a href="README.md">简体中文</a> · <strong>English</strong></p>

<p align="center">
  Host a Deadlock match with your own rules.<br>
  Only the host runs Chaoslock. Friends can join with the standard game.
</p>

<p align="center">
  <a href="https://github.com/IAmNotGrass/chaoslock/releases/latest/download/Chaoslock.exe"><img alt="Download Chaoslock.exe" src="https://img.shields.io/badge/Download-Chaoslock.exe-c9a24f?style=flat-square"></a>
  <img alt="Windows 10 / 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-3b3223?style=flat-square">
  <img alt="Game Deadlock" src="https://img.shields.io/badge/Game-Deadlock-3b3223?style=flat-square">
  <a href="https://github.com/Deadworks-net/deadworks"><img alt="Built on Deadworks" src="https://img.shields.io/badge/Built%20on-Deadworks-6fa99a?style=flat-square"></a>
</p>

## Quick start

**Hosting on Windows?** You need Windows 10 or 11 and Deadlock installed through Steam. The server runs on your PC. Steam relays traffic by default, so you can invite friends without forwarding ports. Your PC’s performance and upload connection still matter.

**Language** · The current development version is **v0.10.0**. In the development build, click **English** at the bottom of the sidebar. Click **简体中文** to switch back. The desktop app and web panel remember the selection on each device. In-game announcements and raw logs keep their original language. The v0.9.66 download still shows its original version number (v1.2.0) and has a Chinese-only interface. On that version, look for 开局 (Host), 创建第一个玩法 (Create your first mode), 保存并选用 (Save & select), 开服 (Start server), and 复制邀请 (Copy invite).

1. Download and run [Chaoslock.exe](https://github.com/IAmNotGrass/chaoslock/releases/latest/download/Chaoslock.exe). It includes the plugin and sets up the server components on first launch.
2. Open **Host** and click **Create your first mode**. Choose **Standard** or **Street Brawl**. To try the default rules, give the mode a name and click **Save & select**.
3. Back in **Host**, set the player limit and an optional password. Click **Start server**. Once the status reads **Running**, click **Copy invite** and send the entire command privately to your friends. Keep Chaoslock open while you play.

**Joining a match?** Everyone, including the host, follows these steps in Deadlock.

1. Enable the console under **Settings → Options**. Press **F7**, paste the full invite command, and press Enter.
2. Pick a team and a hero. In team or all chat, type **`.r`** to ready up. Once everyone is ready, a three-second countdown starts.

<details>
<summary>Host screen and download options</summary>

![The Host tab in Chaoslock](docs/images/host-en.png)

Choose one file from the [latest release](https://github.com/IAmNotGrass/chaoslock/releases/latest).

| What you want to do | Download |
| --- | --- |
| Host on your Windows PC | `Chaoslock.exe` |
| Host on a Linux server and manage it in a browser | `chaoslock-linux-x64` · [Linux setup guide in Chinese](docs/LINUX.md) |
| Add the plugin and its configuration to an existing Deadworks server | `Chaoslock-plugin.zip` |

</details>

## Chat commands

Use team or all chat while waiting for the match to start.

| Command | What it does |
| --- | --- |
| `.r` or `.ready` | Ready up. Also accepts `.准备`. |
| `.unready` | Cancel your ready status and stop the countdown. Also accepts `.取消`. |
| `.amber` / `.sapphire` | Join the Amber or Sapphire team. Ready up again after switching. Also accepts `.黄` / `.蓝`. |
| `.list` | **Development build only.** After picking a hero, restore the persistent list of players who haven’t readied up. Only you see the change. |

> **Using v0.9.66?** You’ll wait on the match map. Type `.名单` to show the list again for eight seconds. The Hideout lobby and `.list` are available in the development build.

The countdown waits for everyone to pick a hero. If someone joins or unreadies during the countdown, it stops. Bots and spectators don’t need to ready up.

<details>
<summary>What carries over into the match? What happens after a game?</summary>

- While you wait, switch heroes, shop anywhere, and try fully upgraded abilities. Both teams have all flex slots unlocked. If you drop below 50,000 souls, the server tops you up to 100,000. Respawns take one second.
- At match start, the server uses your Steam ID to restore your team and hero. Practice items, levels, souls, and extra slots reset.
- **Standard** has a 25-second warmup by default. You can still switch heroes during warmup. **Street Brawl** goes straight from the intro into the first draft. No draft opens while you wait.
- The victory screen stays up for about eight seconds before everyone returns to the lobby. Players ready up again for each game, including after a manual restart.
- In the **development build**, starting the server, restarting a match, or finishing a game takes you to the Hideout. Everyone readies up there before the server loads Midtown. The Abrams and Infernus training bots stay. Matchmaking at the fortune teller’s table is disabled.
- In the **development build**, go to **Host → Lobby settings → Bots** to set a count for each team and choose Easy, Medium or Hard. Bots are off by default. Standard and Street Brawl remember separate settings. When Midtown loads, human players get priority within team and lobby limits. Kicked bots stay out for the rest of the match.

</details>

## Draft Legendaries in round one

1. Create a mode, choose **Street Brawl**, open **Brawl settings**, and expand **Draft weights**.
2. Choose **Round 1**. Drag the two dividers under **Rarity** to **60% normal, 20% rare, 20% legendary**. Leave the other four rounds at their defaults.
3. Click **Save & select**, then start the server from **Host**. If the server was already running, stop it and start it again to apply the new Brawl settings.

![Round 1 with a 60/20/20 rarity mix and default enhancement and bonus item odds](docs/images/brawl-weights-en.png)

**Draft odds** apply to each card. At 20% Legendary, a hand can still have no Legendaries or several. To make one specific item less common, open **Item weights**. Set it to 50% to halve its relative weight, or 0% to ban it.

<details>
<summary>Hands per round, unlimited rerolls, and picking two cards</summary>

By default, each round has three hands. Pick one of three cards per hand, with one reroll per round. You can raise the hand count to four or five. Draft time scales with the number of hands, and combat can begin early once everyone finishes. Set a reroll limit or turn on **Unlimited rerolls**.

**Pick 2 of 3** is off by default. When enabled, pick one card, wait a moment, then pick one of the other two. The first card may still show its icon, but you can’t pick it twice.

</details>

<details>
<summary>How team pairing, enhancements, bonus items, and item weights work</summary>

- **Item budget (Souls) — development build**. Under **Draft weights**, select a round to set a target total for normal items. The game’s original draft order applies by default. Changing odds defaults the affected rounds to **Unlimited**. Individual item weights affect all rounds. You can still select a new target. Rare, Legendary and bonus items can raise the actual total. Heroes always earn the usual Souls.
- Select **All rounds** to set common odds, or edit one round at a time. **Reset** resets one setting in the current scope. **Reset all rounds** resets draft odds and item budgets across rounds and keeps individual item weights.
- The dashed **default odds** guides come from [bot draft samples](tests/StreetBrawl/README.md#原版轮盘抽样). **Not observed** means the outcome didn’t appear in the sample. The game handles any settings you leave at their defaults.
- With custom odds, the **Normal, Rare, and Legendary** percentages add up to 100%. Legendaries come from tier 5. A Rare card is one tier above that hand’s normal tier, capped at tier 4. If the normal tier is already 4, only the Rare flag changes. Enhancement rolls separately.
- With **team pairing**, custom rarity and enhancement rolls give both teams matching counts of those offers for the same hand and round. The actual items roll separately. Rerolls have their own pairing. Unequal team sizes, different reroll counts, or a limited item pool can produce differences.
- Under **Bonus items**, set the odds for zero, one, or two extras. Each card rolls separately, and you collect the extras only if you pick that card. The custom draft favors passive items one tier lower, down to tier 1. It skips banned items, items you own, duplicates in the same hand, and direct recipe conflicts. If necessary it tries nearby tiers or awards fewer extras.
- Under **Item weights**, search by name or category. Legendaries have their own category. Select **Modified** to show only edited items. Enter a whole percentage from 0% to 1000%. The default is 100%. Scroll over an item to adjust by five percentage points, or hold Shift while scrolling or use the input’s arrow keys for one-point steps. Keep at least three items available per tier.
- Item weights apply within a tier across all five rounds, including custom bonus items. Replacements avoid owned items and duplicate offers in the same hand. They don’t inherit the original card’s extras. If the target pool runs out and the original card is above the target tier, the draft prefers unowned items from lower tiers. Extensive bans can force a pick from another tier.

</details>

<details>
<summary>Seasonal events and item corruption</summary>

Enable **Christmas** under **Match settings** in Standard or **Brawl settings** in Street Brawl. Each mode saves its own settings. Both default to off. Expand **Gift weights** to adjust holiday item weights. Turning the event off preserves your settings. Restart the server after changes. This feature depends on the seasonal resources in your installed game build.

In Standard, the vendor restocks according to match time. Street Brawl uses the game’s holiday draft rules. Normal draft odds and pick-two settings apply only to regular cards.

**Item corruption** is off by default in Street Brawl. When enabled, the server attempts to grant one corruption after the round 5 draft. The extra opportunity expires when combat starts. We’ve verified the server-side allowance. Selecting and corrupting an item still needs testing with human players.

</details>

## Custom rules

Both Standard and Street Brawl let you combine rules. Click an entry in **Preview** on the right to jump back to its settings. The copy button beside the heading copies a description you can share with friends.

| Try this | Where to set it under Modes |
| --- | --- |
| Give everyone Bebop’s Grapple Arm in slot 3 | Go to Match rules → Ability kit → Shared. Put Grapple Arm in the third slot and leave the others blank. |
| Pit giants against tiny heroes | Under Match rules → Player size → By team, set each team’s size and stats separately. |
| Start everyone with two enhanced Legendaries | Under Match rules → Random Legendaries, set Items per player to 2 and Item variant to Enhanced. |
| Give specific items to one team | Open Items & effects, pick an item and choose a team. You can also enable persistent effects. |
| Buy a second copy of an item | Enable Match rules → Shop & inventory → Buy duplicates. At a shop or your fountain, right-click an owned item in the shop catalog to buy another. Left-click to sell. |
| Change the rules every 30 seconds | Under Random events, turn on Timed rotation. Pick events and adjust their weights. |

<details>
<summary>Editing, saving, and copying modes</summary>

![Mode editor with Grapple Arm in slot 3 and Close Quarters as a starting item](docs/images/editor-en.png)

- Assign a set of abilities to each team, or click a hero portrait to use the whole kit. In shared-kit mode, leaving all four slots empty gives everyone the same random kit. You can cap each ability’s cooldown separately. Leave the cap blank to keep the original cooldown.
- Shrink or enlarge everyone, or give each team a different size. Enlarging everyone defaults to 1.5× and only changes size. With different sizes per team, you can also tune resistances, movement speed, and other stats.
- If you combine fixed gear with random Legendaries, the server grants fixed gear first. Random picks skip owned items. Players with limited space may receive fewer items.
- Set the Standard warmup length in **Match settings**. Both modes support duplicate heroes, locking heroes after the start, and a match intro.
- **Save** or Ctrl+S keeps the editor open. **Save & select** returns to the Host tab. To keep the original, use the copy icon in **Library** and name the copy. You can delete modes from the library or the Host tab unless they’re in use.

</details>

### Random events

By default, the first timed event starts 30 seconds into combat when you enable the timer. Another takes its place every 30 seconds. Set the first delay and the interval separately. You can also trigger extra events when a Walker or the Mid Boss dies. The timer starts after warmup in Standard and when combat begins in round one of Street Brawl.

A short heads-up appears three seconds before each change. The game announces the event and its effect when it starts. The draw avoids conflicts and favors events you haven’t seen this match. A ✓ below means you can set up a similar effect as a match-long rule.

<details>
<summary>All 22 events</summary>

| Event in Chaoslock | What happens | Match-long |
| --- | --- | --- |
| Ability Shuffle | Shuffle abilities among players, keeping each ability in its original slot. | — |
| Werewolf Night | Everyone gets Silver’s maxed-out werewolf transformation for the duration. | — |
| Goo on the Loose | Everyone rolls around in Viscous’s maxed-out Goo Ball until the event ends. | — |
| Check In | Everyone checks into the Doorman’s hotel. Leave and you get sent right back. | — |
| Copycats | Everyone uses the same hero’s abilities. | ✓ |
| Lash Time | Everyone gets Lash’s fully upgraded kit. His non-ultimate abilities have a 0.5-second cooldown. | ✓ |
| Plants vs. Zombies | One team gets Graves’s claw and ultimate. The other gets mini turrets and walls. Cooldowns are fixed. | ✓ |
| Unlimited Abilities | Most active abilities have a 0.1-second cooldown cap. Ground fire, turrets, and some channels can outlast the event. Transformations and certain defensive buffs expire with it. [Detailed rules in Chinese](docs/EVENTS.md) | ✓ |
| Fast Stamina | Stamina recovers much faster. | ✓ |
| Legendary Drop | Everyone gets a random Street Brawl Legendary. | ✓ |
| Enhanced Shop | All items bought during the event are enhanced. | ✓ |
| Corrupted Shop | Tier 3 and 4 purchases are corrupted. | ✓ |
| Buy duplicates | At a shop or your fountain, right-click an owned item in the catalog to buy another copy. Left-click to sell. | ✓ |
| Fists Only | Everyone gets enhanced melee gear, a silence, and a disarm. Buying and selling are disabled. | — |
| Seraphim | Everyone gets Seraphim Wings. | — |
| All Slots | Unlock all flex slots for both teams until the match ends. | ✓ |
| Giants vs. Minis | One team grows larger and tougher. The other gets smaller and faster. | ✓ |
| Shrink Potion | Everyone shrinks. | ✓ |
| Rejuvenator Rain | Six Rejuvenators spawn at random locations. | — |
| Sinner’s Jackpot | Thirty fully charged Sinner’s Sacrifice machines appear. Unbroken machines stay until the match ends. | — |
| Rift Army | All lane troopers become Rift Troopers and drop no souls. | ✓ |
| Stealth Duel | Proximity won’t reveal you. Melee hits from stealth steal bullet and spirit resistance and deal damage over time. | ✓ |

</details>

## Managing a match

Open **Match → Overview** for scores, souls, kills, deaths, and assists. You can also switch teams, kick players, add bots, pause, and restart. During a match, the map shows heroes, lane units, neutral camps, buildings, and ziplines. Hover over a player on the scoreboard to highlight their hero.

![Match overview with the live map on the left and scoreboard on the right](docs/images/live-en.png)

Open **Match → Network** to check player latency, packet loss in both directions, and jitter. Steam selects a relay automatically by default. You can choose Hong Kong, Singapore, Tokyo, or Seoul and compare the server’s direct and best-route latency once it’s running. Your choice applies to the server’s relay entry point. Steam selects each player’s entry point separately.

**Replays** records SourceTV demos automatically and keeps them for three days by default. Copy any demos you want to keep before they expire, or change the retention period on this tab.

<details>
<summary>How to watch a replay</summary>

Find the match on the **Replays** tab. Copy its `.dem` file to `game/citadel/replays/` inside your Deadlock installation. For a file named `match.dem`, enter `playdemo replays/match` in the game console.

![The Replays tab](docs/images/replays-en.png)

</details>

## FAQ

<details>
<summary>Why does Windows show a SmartScreen warning?</summary>

The v0.9.66 Windows executable is unsigned, so you may see a warning on first launch. Check that you downloaded the file from the [project’s GitHub releases](https://github.com/IAmNotGrass/chaoslock/releases). Avoid running copies from unknown sources.

</details>

<details>
<summary>Why can’t my friends connect?</summary>

Check that the server status reads **Running**. Click **Copy invite** again and have your friends paste the full command into the game console. Stopping and starting the server can change the Steam relay address. Send a fresh invite when it changes.

For **Direct IP** on a LAN, use the host’s local address. Direct connections over the internet usually require a public IP and UDP port forwarding to the host PC. The default port is 27015. You can change it under **Settings**.

</details>

<details>
<summary>Why does the game start lagging after several matches?</summary>

First check player latency and packet loss under **Match → Network**. Then check available memory and upload usage on the host PC. The server can use more memory after repeated map changes. If memory is low, close unused apps or stop and restart the server between games.

The development build warns the host when available physical memory stays below both 2 GiB and 10% of the system total for at least 30 seconds. It won’t stop the server automatically.

</details>

<details>
<summary>Does Chaoslock modify my game files? Why is the server folder so large?</summary>

The Windows app keeps the server in a separate folder. If Deadlock is installed on C, the folder is `%LOCALAPPDATA%\Chaoslock`. Otherwise it’s `X:\Chaoslock` on the game drive. Most game assets are shared through hard links, so the folder may look much larger in Explorer than the extra disk space it actually uses. Server components, configuration files, and demos take additional space.

If Steam can’t update Deadlock while the server is running, stop the server first.

</details>

<details>
<summary>How do I update Chaoslock or install WebView2?</summary>

Stop the server, quit Chaoslock, and replace the executable with the new `Chaoslock.exe` from [GitHub Releases](https://github.com/IAmNotGrass/chaoslock/releases/latest). Your settings and modes are stored separately.

The Windows app uses WebView2 to display its interface. If it’s missing, install the [WebView2 Runtime from Microsoft](https://developer.microsoft.com/microsoft-edge/webview2/) and reopen Chaoslock.

</details>

<details>
<summary>How do I report a problem?</summary>

Click **Settings → Export logs**. Open a [GitHub issue](https://github.com/IAmNotGrass/chaoslock/issues) with your Chaoslock version, base mode, steps to reproduce the issue, and relevant logs. Remove passwords, invite commands, and personal information before posting.

</details>

## Development

The following guides are in Simplified Chinese.

- [Building, configuring, and running console commands](docs/DEVELOPMENT.md)
- [Event behavior, match startup, and known limitations](docs/EVENTS.md)
- [Interface and interaction guidelines](docs/UI.md)
- [Roadmap and test results](docs/ROADMAP.md)

## Credits

Thanks to [GlutenSnake](https://www.youtube.com/@glutensnake), whose Deadlock videos inspired many of these game modes.

Chaoslock runs on [Deadworks](https://github.com/Deadworks-net/deadworks). The banner uses a recolored version of the Deadworks icon (© Deadworks, [MIT license](docs/images/src/LICENSE-deadworks.txt)).

## License

Starting with v0.9.63 (formerly v1.1.0), Chaoslock’s own code and documentation use the [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE). Use and redistribution are subject to the exclusions in Section 2 and the license notice requirements. Earlier releases retain their original license. Third-party components retain their respective licenses. See the [development guide](docs/DEVELOPMENT.md) for details.
