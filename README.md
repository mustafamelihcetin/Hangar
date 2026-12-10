# Hangar

All your projects on one calm screen. Hangar finds project folders, shows each one's git state (changes, branch, push/pull), last commit and last backup, and opens it in VS Code, Explorer or Windows Terminal with one click.

- Star a project to keep it on top; right-click a card to hide it.
- Settings live in `%AppData%\Hangar\settings.json` (roots, hidden, pinned, backup log).

Requires the .NET 10 SDK on Windows: `dotnet build Hangar.slnx -c Release`, `dotnet test`.
