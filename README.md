> **the end:** this repo is archived and no longer maintained.

the upstream Wuber repo was archived after drama accusing the addon of breaking Blizzard's TOS via a privately issued "VIG" / founder mark that could put drivers ahead of cheaper ones in the booking queue. there's no public proof VIG was ever sold and the priority sort was removed in Wuber 3.0.3 anyway, but the owner walked away and the community has moved onto forks.

for clarity: `wuber-helper-linux` never had any VIG, payment, or priority code. it only reads Wuber's saved file, syncs your selected characters, and writes the shared list back. leaving this up read-only if you're still on 3.0.3+ or want to fork it.

# Wuber Helper

Wuber Helper is an optional companion app and list service for the Wuber World of Warcraft addon that lets players add their characters to the shared Wuber list, remove them at any time, and fetch the current list for their realm type and faction. Licensed under GPL-3.0.

This fork adds a Linux tray app.

## Linux install

```bash
curl -fsSL https://raw.githubusercontent.com/uncleLukie/wuber-helper-linux/main/install.sh | bash
```

See [INSTALL.md](INSTALL.md) for Arch and other distros.
