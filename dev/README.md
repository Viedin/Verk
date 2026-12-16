# Developing Verk

## Build and test

From the repository root, run `dotnet build Verk.slnx` to pack the client and CLI into `artifacts/packages`. Then run `dotnet build dev/fixture/Example.cs` to check the packaged client in a standalone file. Check the packaged Razor support with the [temporary CLI setup](#api-and-cli) below. Generate a fresh widget and app in the temporary directory so the checks work from a clean clone.

Run `dotnet test Verk.slnx` without Docker. [TestHost](../Verk.Host.Tests/TestHost.cs) provides a temporary SQLite database, workspaces, a controllable clock and a fake `IWorkerRuntime`. Use the [manual checks](#manual-checks) for real workers or the [HTTPS setup](../docs/guide.md#run-it-in-docker-with-https-development) for Caddy and the NuGet feed.

## Publishing the host image

[GitHub Actions](../.github/workflows/ci.yml) checks pull requests and pushes to `main`. After the checks pass on `main`, it publishes the Linux AMD64 and ARM64 host image to `ghcr.io/viedin/verk` with both `latest` and the full commit SHA as tags. After the first publish, [set the package visibility to public](https://docs.github.com/en/packages/learn-github-packages/configuring-a-packages-access-control-and-visibility) so the [quick start](../README.md#quick-start) works without a registry login.

To pin a build, put `VERK_IMAGE=ghcr.io/viedin/verk:<commit-sha>` in the Compose directory's `.env` file and run `docker compose up -d`. The host still builds its own worker image on demand.

## Dashboard forms

Follow [CredentialsPage.razor](../Verk.Host/Features/Credentials/CredentialsPage.razor) for a named `EditForm` with a `SettingInput` model.

- Match `FormName` to `[SupplyParameterFromForm(FormName = ...)]`. Initialize a nullable model before rendering and use `@bind-Value="Input!.Name"`. Read credentials from an unbound password input.
- Pass a string variable as `Json="@result"`. Writing `Json="result"` passes the literal word.
- Razor trims leading whitespace inside elements. Write `Remove<span class="visually-hidden">@($" {name}")</span>` so screen readers hear separate words.

## Jobs and apps

The [job guide](../Verk.Host/Features/Jobs/JobGuide.md) is the source for `verk guide`, `/api/guide` and the host's `/AGENTS.md`. The host substitutes its URL for `{host}`. Keep workspace instructions short so they always point to the current guide.

For changes to how people write or run jobs and apps, update the [README](../README.md) and job guide together. Check these other places for the same change.

| Change | Keep in sync |
| --- | --- |
| Public client API or local environment variables | Both API tables, local examples and errors in `Verk.Client` |
| Literal key detection or email usage | `JobSource`, client errors, `RunLauncher` and `RunExecutor`. Scan only the C# program. Pass only declared keys and include SMTP settings only for `SendEmailAsync`. |
| Client major version | `JobSource.ClientReference`, `NewCommand` templates and the [standalone fixture](fixture/Example.cs). `JobSource.Prepare` inserts or replaces the package line. |
| Schedule syntax | `JobSource`, `JobSchedule` and `GetStartedPage.razor`. Validate every upload and reject schedules on apps. |
| File layout or naming | `NewCommand`, `JobFile`, `NewJobPage.razor`, `GetStartedPage.razor`, `VerkTools` and the examples. Upload `Run.cs` and its sibling `Widget.razor` for a snapshot, or `Run.cs` and top-level `Pages/*.razor` for an app. |

### Upload and deploy

- Validate with `JobSource.Problem` and `JobPages.Problem` on every entry path. `JobSourceRequest.Pages` maps filenames to sources. A null value means a single-file job. A lone `Widget.razor` is saved as `WidgetSource`, leaving `PagesJson` for live apps. Both files participate in version matching. `JobActions.GetSource` returns the same upload shape for MCP and the API.
- The dashboard creates single-file jobs at `/jobs/new`. `JobStore.TryCreateJob` checks that the name is unused in the same transaction that inserts the draft. Use the CLI or MCP to create widgets and apps or update existing code.
- Each upload gets a fresh `JobVersion.Id`, even when it reuses the draft number. `RunStore.PassedTest` checks that ID.
- API and MCP tests reuse a matching latest version through `JobStore.Save`. Deployment checks the latest ID and successful test. API and MCP also compare the submitted program and pages. **Run now** and schedules use the deployed version.

### Run and recover

See [how a job runs](../docs/guide.md#how-a-job-run-works) for queueing, scheduling and output limits.

- `WorkerContainer` sets `VERK_HOSTED` and sends one JSON message on stdin. Both sides use [RunPayload](../Verk.Client/RunPayload.cs). Route worker output through `RunLog`, which redacts credentials and the SMTP password before flushing. Variables are plain text.
- `RunStore.SaveCompleted` validates the optional report and saves it with the result and state in one transaction. Only successful non-test runs advance `JobState`. `ReportStore` selects published editions from successful deployed job runs. Tests keep their previews on the run page. Deleting a job or app removes its pins, state and saved database. Its run outputs stay in history.
- To check reports, run the [weekly orders example](../README.md#publish-your-first-report) on the temporary host below. Run the deployed job twice and check the latest and previous editions. Confirm that a test run only previews the report.
- `AppProject` stages a read-only Web SDK project under `work/app`. For a snapshot widget it supplies an HTML renderer. The worker follows the job lifecycle and must publish a widget. For an app, the worker builds the project and must return HTTP 2xx for `GET /`. Tests stop there. `AppManager` runs live servers outside the job queue. The timeout covers startup. `AppEnabled` controls restart.
- Treat `/out/database.db` as bytes. Never open it with SQLite on the host. Save after the deployed worker exits, including on replacement and shutdown. Preserve failed saves for recovery.
- Label each worker and dedicated app bridge `verk.run=<run id>`. At startup `RunProcessor` cleans up resources for its database's pending runs before recovery. Recover only the current deployment's `Running` or `SaveFailed` app runs. Discard tests and failed startups.

## Packages and workers

- Put job helpers in `Verk.Client`. Every run restores its dependencies, so weigh additions carefully. Keep `Verk.Cli` dependency-free. The CLI links the host's `ApiContracts.cs` and `KeyName.cs`.
- `PackVerkPackages` restores both projects before packing because publishing the host alone omits the CLI. The anonymous feed serves only `Verk.Client` and `Verk.Cli`. Keep `PackageBaseAddress` for restores and `RegistrationsBaseUrl` for tool installs.
- Map `Verk.*` and `Kvarn.*` exclusively to Verk in every `nuget.config`. `NewCommand` uses the host feed, `dev/fixture/` uses `artifacts/packages` and `RunWorkspace` uses `work/packages`. Keep the AOT override in `build/Verk.Client.targets` so reflection-based JSON works in file-based jobs.
- [Verk.Client.targets](../Verk.Client/build/Verk.Client.targets) imports the Razor SDK for file-based `Run.cs` programs with a sibling `Widget.razor` or a `Pages/Home.razor`. Apps include only direct children of `Pages/`. The client package and the host share the router, renderer and imports in `Verk.Client/build/`. The worker uses the Web SDK project staged by `AppProject` and adds frame hosting for live apps.
- Keep `--init` so crashes don't hang until timeout. Run as `app` with `--cap-drop ALL`, `no-new-privileges` and memory, CPU and process limits. In `Worker.Dockerfile`, give `app` ownership of `/nuget` and clean `/tmp` as root before switching back.
- [Pre-rename programs](../docs/guide.md#moving-from-kvarn) can use the previous client from the host's private `legacy/` folder. This package is optional on new installations. Keep it out of the public feed and preserve the package source mappings even when it is absent.
- Mount only the run's `work/` and `out/`. The worker needs write access to `out/`. Keep app source read-only. Publish only live app ports, on loopback with a separate origin per run. Use `/apps/{name}` for stable links.

## Host data and access

- SQLite can't sort `DateTimeOffset` directly. Order runs by their version-7 GUID `Id`. `VerkDbContext` stores enums as strings.
- `SecretCipher` binds each encrypted value to its name with AES-GCM. Keep the master key outside `DataPath`. Preserve the startup failure in `CredentialStore.EnsureMasterKey` if stored credentials or an SMTP password cannot be decrypted.
- Keep the default `AllowedHosts` and proxy trust limited to loopback. See [hosting for your team](../docs/guide.md#hosting-for-your-team) for the sign-in boundary.
- `UseApiTokens` reads endpoint metadata after routing. Keep it on both `/api` and `/mcp`, since MCP skips endpoint filters. Generate tokens from 32 random bytes and store only their SHA-256 hashes.
- `ReportProblems()` maps `ApiProblem` to HTTP problem details and `VerkTools` maps it to `McpException`.

## Manual checks

Run the following from the repository root after building. Start a throwaway host in one terminal. Use a directory Docker can mount. Development mode serves the dashboard's static assets without a launch profile.

```sh
scratch=$(mktemp -d /tmp/verk.XXXXXXXX)
ASPNETCORE_ENVIRONMENT=Development \
Verk__DataPath="$scratch/data" \
Verk__MasterKeyPath="$scratch/keys/master.key" \
Verk__WorkPath="$scratch/work" \
Verk__DashboardOrigin=http://127.0.0.1:5081 \
dotnet run --project Verk.Host --no-build --no-launch-profile --urls http://127.0.0.1:5081
```

### Dashboard

Once the host is listening, open a second terminal at the repository root. Test a single-file job. Each POST uses the cookie and antiforgery token from its form page.

```sh
export VERK_URL=http://127.0.0.1:5081
client=$(mktemp -d /tmp/verk-client.XXXXXXXX)

verk_form_token() {
  curl -fsS -c "$client/cookies" "$VERK_URL/$1" |
    grep -o 'name="__RequestVerificationToken" value="[^"]*"' | cut -d '"' -f 4 | head -n 1
}

curl -fsS -b "$client/cookies" -F _handler=new-job \
  -F "__RequestVerificationToken=$(verk_form_token jobs/new)" \
  -F Input.Name=Hello --form-string 'Input.Code=Console.WriteLine(42);' "$VERK_URL/jobs/new"
curl -fsS -b "$client/cookies" --data _handler=test-draft \
  --data-urlencode "__RequestVerificationToken=$(verk_form_token jobs/Hello)" \
  "$VERK_URL/jobs/Hello"
```

Open [Hello](http://127.0.0.1:5081/jobs/Hello) and check the test log for `42`. Deploy the draft and verify that it appears under **Jobs** with no pin control.

For a dashboard check, complete the [temporary CLI setup](#api-and-cli) below. Check the DailyOrders preview, then choose **Run now** in its Library menu. Create and deploy three more [Razor widgets](../docs/guide.md#razor-widgets) under distinct names. Leave one waiting for its first snapshot.

1. In **Library** (`/library`), check that all four widgets appear. Pin one, open **My desk** (`/`) and use **Add** to pin the others. Check that each disappears from the picker. Publish the waiting widget and refresh the desk.
2. Use **New desk** to copy **My desk**. Unpin a widget from the copy and switch back to verify the original layout is intact. Check that the Library targets the selected desk. Choose **Edit** and check the title and management links. Drag a widget into an empty row and leave a gap above it. Resize from a bottom-right corner. Verify that widgets snap to grid lines without overlapping. Choose **Save** and check the positions, gaps and dimensions after reload.
3. Try **Move** followed by an empty cell, arrow keys, **Swap here**, the size controls, **Reset size** and **Unpin**. Choose **Cancel** and check that the saved layout returns.
4. On a wide screen, choose **Auto-fit** and set all four widgets to quarter width. Check for a single column at phone width, then return to the wide screen and check for four columns. A fresh browser profile should start without pins.
5. Check the widget links from the dashboard and the test preview. Links should stay inactive during **Edit**.

### API and CLI

In the second terminal, create a temporary token for the [API and MCP](../docs/guide.md#access-tokens-the-api-and-mcp). Use the environment overrides to keep the CLI login untouched.

```sh
VERK_TOKEN=$(curl -fsS -b "$client/cookies" --data _handler=create-token \
  --data-urlencode "__RequestVerificationToken=$(verk_form_token tokens)" \
  --data Input.Name=SmokeTest "$VERK_URL/tokens" |
  grep -o 'value="verk_[A-Za-z0-9_-]*"' | cut -d '"' -f 2)
export VERK_TOKEN

curl -fsS -H "Authorization: Bearer $VERK_TOKEN" -H "Content-Type: application/json" \
  -d '{"source":"Console.WriteLine(42);"}' "$VERK_URL/api/jobs/Answer/test"
```

Use the returned `id` to request `GET /api/runs/{id}?logsFrom=0` with the same bearer token. Expect `42` in the logs.

Install the CLI from the local build because `dotnet tool install` requires HTTPS for a remote feed. Generate the widget and app outside the repository. `verk run` builds the complete app in the worker.

```sh
dotnet tool install Verk.Cli --tool-path "$client/tools" --source "$PWD/artifacts/packages"
(
  cd "$client" || exit 1
  export XDG_CONFIG_HOME="$client/config"
  ./tools/verk new DailyOrders --widget &&
  dotnet build DailyOrders/Run.cs -p:RestoreNoHttpCache=true &&
  ./tools/verk run DailyOrders &&
  ./tools/verk deploy DailyOrders &&
  ./tools/verk new Counter --app &&
  dotnet build Counter/Run.cs -p:RestoreNoHttpCache=true &&
  ./tools/verk run Counter &&
  ./tools/verk deploy Counter
)
```

1. Check that **Library** lists the deployed counter. Its management page should offer server controls and no code upload. Pin it to **My desk**.
2. Click **Add one** twice inside the tile. Verify that each click increments the count by one and leaves you on My desk. Choose **Edit**, check that the button is inactive, then **Cancel**.
3. Choose **Edit**, select the app’s title and verify that the full page shows the same count. Click **Add one** there and reload My desk to check that the tile reflects the change.
4. Restart the app and check that its SQLite count survives.

```sh
XDG_CONFIG_HOME="$client/config" "$client/tools/verk" stop Counter
XDG_CONFIG_HOME="$client/config" "$client/tools/verk" start Counter
```

To check persistence with an [app that uses SQLite](../docs/guide.md#keeping-a-sqlite-database), save a value, stop and restart the app, then verify the value survives.

### Inspect and clean up

Unset `VERK_TOKEN` and `VERK_URL` in the second terminal. Stop the host with Ctrl+C in the first terminal, then check its database and workspaces there.

```sh
sqlite3 "$scratch/data/kvarn.db" "SELECT Id, JobId, VersionNumber, Trigger, Status, Error FROM Runs ORDER BY Id DESC LIMIT 5"
sqlite3 "$scratch/data/kvarn.db" "SELECT Title, length(Json) FROM RunReports WHERE RunId = (SELECT Id FROM Runs WHERE JobId = 'DailyOrders' ORDER BY Id DESC LIMIT 1)"
sqlite3 "$scratch/data/kvarn.db" "SELECT Name, length(EncryptedValue) FROM Credentials"
docker ps -a --filter label=verk.run
docker network ls --filter label=verk.run
```

Check that `$scratch/work` is empty or absent and that no containers or networks from **this test** remain. Other hosts can have the same label. If testing credentials, use a dummy value and verify it never appears in `kvarn.db`, `kvarn.db-wal` or logs. Discard both temporary directories after the checks.
