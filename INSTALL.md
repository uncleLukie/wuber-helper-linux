# Install Wuber Helper on Linux

## One line

```bash
curl -fsSL https://raw.githubusercontent.com/uncleLukie/wuber-helper-linux/main/install.sh | bash
```

That installs the latest GitHub release into `~/.local`. On Hyprland, Super+F then type `wuber`.

## Arch Linux

The same one-liner works on Arch. It does not need the AUR.

To install somewhere else:

```bash
PREFIX=$HOME/.local bash install.sh
```

## Other Linux

The release tarballs are self-contained `linux-x64` and `linux-arm64` builds. Unpack one and run `./wuber-helper`, or use the install script above.

A release is published for each commit to `main`. The app checks that release once a day and shows a notice when a newer one is out.
