# Security policy

## Reporting a vulnerability

Please do not report security problems in public issues, pull requests or discussions.

Report them privately instead: open this repository's **Security** tab and click **Report a
vulnerability**, or go straight to
<https://github.com/sudo-csmith/telemetry-tamer/security/advisories/new>. Only you and the
maintainers can see the report.

It helps to include:

- what the problem is and what someone could do with it;
- the steps to reproduce it;
- the commit you tested and your Windows version.

Please allow reasonable time for a fix before you disclose the problem publicly.

## What matters most

Telemetry Tamer changes system settings, and one of its steps runs with administrator rights, so
these are the most important kinds of problem:

- a way to make the administrator step change anything other than what a check lists, or remove
  anything other than Telemetry Tamer's own undo data;
- a way for another program or user to tamper with the undo data, or with what the app reads;
- any network connection made by the app, which should never happen.

Fixes go into the latest version on the `main` branch.
