# Error reports without a GitHub account

When something goes wrong the app shows a screen with exactly what would be shared. **Send to developer** posts the report
straight to your own form or mailbox, so end users need no account and no browser.

## Set it up (once)
Edit `src/RadialLauncher.App/Assets/report-endpoint.json`:

```json
{ "url": "https://formspree.io/f/xxxxxxxx", "accessKey": "", "email": "you@example.com" }
```

* `url` – an HTTPS form relay that e-mails you each POST. Free options: **Formspree** (`https://formspree.io/f/<id>`),
  **Web3Forms** (`https://api.web3forms.com/submit`, put your key in `accessKey`), **Getform**. The app sends JSON with
  `subject`, `message` (the full report, shortened to 60 000 characters), `name`, `from_name`, `_subject` and, when set, `access_key`.
* `email` – optional. Adds an **Email the developer** button that opens the user's mail app with the report.
* Both empty: the screen falls back to the GitHub issue page, *Copy details* and *Save diagnostics (zip)*.

The file ships inside the app, so the address is public: use a relay that you can rate-limit or disable, never a secret key.
Reports contain the app version, OS, shortened paths, the error and the last log lines; passwords are never logged.
