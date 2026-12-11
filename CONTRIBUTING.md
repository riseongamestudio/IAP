# Contributing to IAP

Read the [RiseOn tooling rules](https://github.com/riseongamestudio/upm/blob/aaf247b2f062e299945a67000425bd593d700074/CONTRIBUTING.md)
before changing the package. Use Python 3.11+ and the pinned launcher:

```text
python tools/riseon.py bootstrap
python tools/riseon.py check --worktree --repository riseongamestudio/IAP
```

Keep C# files in the repository's CRLF format, preserve existing Unity GUIDs and
metadata, and record behavior and migration notes in `CHANGELOG.md`. Do not add
secrets to the repository. Review a fresh Unity sandbox when changing runtime or
Editor behavior; the validator does not replace compilation or Unity tests.

Release work must use the documented RiseOn release workflow and a dry run before
any remote operation. This repository's package is `com.riseon.iap` and its
namespace is `RiseOn.Iap`.
