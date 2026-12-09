# HMS local helper

Run the HMS app on this PC from one script: status, update to main, build, tests, migrations,
start and stop. Windows PowerShell 5.1 or later.

- API: http://localhost:58158 (`dotnet run --project backend/src/HMS.Api`)
- Web: http://localhost:5173 (`npm --prefix frontend/web run dev`; its `predev` rebuilds `@hms/shared`)
- Database: the PostgreSQL connection in `backend/src/HMS.Api/appsettings.Development.json`.
  The API migrates only the Platform database on start. Tenant databases (default `hms_lhs`)
  are migrated by the `migrate` action (or Platform admin > Hospitals > Migrate in the app).

## Use

Double-click `HMS-Local.cmd` for a menu, or run an action:

```powershell
.\scripts\dev-local\HMS-Local.cmd start
```

| Action       | What it does |
|--------------|--------------|
| `status`     | Branch, how it compares with origin/main, servers, API health, pending migrations |
| `start`      | Opens the API and the web app in their own PowerShell windows, waits until `/health` and `/login` answer, opens the login page |
| `stop`       | Stops both servers (the whole `dotnet run` tree, so no `HMS.Api.exe` is left on 58158) and closes the windows it opened |
| `restart`    | `stop`, then `start` |
| `update`     | `git fetch`, then switches to `main` and fast-forwards, only if there are no uncommitted changes and the current branch is already merged into origin/main |
| `build`      | Stops the servers, clean-builds `@hms/shared`, type-checks and builds the web app, `dotnet build backend/HMS.sln` (errors only) |
| `test`       | `HMS.UnitTests` and `HMS.ArchitectureTests` (integration tests need Docker, so they are skipped) |
| `migrations` | Pending EF migrations per module for the tenant database |
| `migrate`    | Applies them with `dotnet ef database update --context <Module>DbContext` in the tenant migration order; asks first unless `-Yes` |
| `ready`      | `stop`, `update`, `build`, `migrate`, `start` (`-WithTests` adds the tests) |

Options: `-Tenant hms_demo_hospital` (another tenant database), `-Yes` (don't ask before
migrating), `-WithTests`, `-NoBrowser`.

## Notes

- Nothing here drops, resets or deletes data. The database password is read from
  `appsettings.Development.json` and never printed.
- To stop a server by hand, press Ctrl-C in its window before closing it. Closing a `dotnet run`
  window directly leaves `HMS.Api.exe` running on 58158; `stop` cleans that up.
- Known, harmless: the API shows daily-backup `fail:` lines (`pg_dump` is not on PATH), and the
  login page gets 401s for branding/logo before you sign in.
- `migrate` doesn't re-sync Super Admin permissions. If a migration added permissions, also run
  Platform admin > Hospitals > Migrate in the app, then sign in again.
