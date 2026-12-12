# Security policy

D7M Services runs as administrator on Windows and asks for root through `pkexec` on Linux. It installs software, edits server configs and updates itself. Security reports are taken seriously.

## Supported versions

Only the [latest release](https://github.com/iYsood/setup_new_pc/releases/latest) gets fixes. D7M updates itself, so most users move to a fix within hours of its release.

## Reporting a vulnerability

**Don't open a public issue.** Report it privately through GitHub:

1. Open the repository's **Security** tab.
2. Choose **Report a vulnerability**.

Please include:

- what an attacker could do, and what they need first (local user, same network, a malicious download mirror…)
- steps to reproduce, or a proof of concept
- the D7M version and the OS

You'll get a first reply within a week. Once a fix is released, the advisory is published with credit to you, unless you'd rather stay anonymous.

## What D7M does to stay safe

- **Downloads** come from each vendor's official source over HTTPS.
- **Self-updates** must match the SHA-256 that GitHub lists for the release file. If the digest is missing or doesn't match, nothing is installed.
- **Commands** get their arguments as a list, not a shell string. Package ids, Flathub ids and paths are validated before they reach a command line.
- **Secrets:** the MariaDB root password never appears in a command line or the log. Saved secrets (a GitHub token, the hands-free queue) are encrypted with Windows DPAPI for the current user.
- **Config changes:** Apache changes are tested with `httpd -t` or `apachectl -t` and rolled back if Apache rejects them. Security options can be turned off again.
- **The UI** is embedded in the app and served from a private origin. It never loads remote scripts.

## Not in scope

- SmartScreen warnings. The release files aren't code-signed yet, so Windows may warn on the first run; that's known.
- Weaknesses in the apps D7M installs. Report those to their vendors.
