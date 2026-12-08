# NetTimeCheck - A Guided Tour for Developers New to .NET

This document assumes you can program a little (any language) but have never built a
.NET desktop app. It explains the toolchain, the build loop, and the C# in this repo,
in the order you will actually meet them.

If you only read one section, read [Build and run](#4-build-and-run).

---

## 1. What this app is

NetTimeCheck is a Windows GUI. For every address in a /24 (254 hosts) it answers two
questions:

1. Is the host reachable? (ICMP ping)
2. What time does the host think it is, and how far off is that from my PC?

It is **read-only**. It never sets a clock. It runs on an air-gapped network, so it must
not download anything, phone home, or talk to any address outside the subnet it scans.

---

## 2. The five words you need first

| Word | What it means here |
|---|---|
| **C#** | The language you write. Files end in `.cs`. |
| **.NET** | The platform that runs C# code: a runtime plus a big library of types (`System.Net`, `System.IO`, ...). |
| **.NET Framework 4.8** | The *old*, Windows-only .NET. Ships with Windows 10 (1903+) and Windows 11. Our app **targets** this, so it runs on operator PCs with nothing installed. |
| **.NET 8 SDK** | The *modern* build tool (`dotnet.exe`). We use it only to compile. It can produce a .NET Framework 4.8 app. |
| **WinForms** | The GUI library we use (`System.Windows.Forms`). Old, boring, and present on every Windows box. |

The pairing confuses almost everyone at first:

> **You build with the .NET 8 SDK, but the finished exe runs on .NET Framework 4.8.**

The SDK is a compiler plus project tooling. The *target framework* (`net48`) decides
which APIs you are allowed to call and what the output needs at runtime. The compiler
refuses anything newer than 4.8, which is exactly what we want: a single `.exe` that
runs on a stock Windows 10/11 machine.

### Why not the modern .NET (net8.0-windows)?

Because a modern .NET app needs either a runtime installed on the operator PC or a
"self-contained" publish that is tens of megabytes. Operators carry this tool on
approved media to air-gapped machines where installing anything is painful. One small
exe beats a 70 MB folder.

The cost: you are writing against a 2019-era API surface, with C# 10 syntax. That
combination is fine, but some modern conveniences are missing. See
[What will not compile](#11-what-will-not-compile).

---

## 3. One-time setup

You need two separate installs. Both are one-time, on your **dev** PC only.

### 3.1 The .NET 8 SDK (the build tool)

Download the **SDK** (not just the runtime) from Microsoft, install, then check:

```
dotnet --list-sdks
```

Expected, something like:

```
8.0.428 [C:\Program Files\dotnet\sdk]
```

If `dotnet` is not recognised, the installer did not add it to `PATH`; open a new
terminal first, then reboot if it still fails.

### 3.2 The .NET Framework 4.8 Developer Pack (the reference assemblies)

This is the piece people forget. To compile against .NET Framework 4.8, the compiler
needs that framework's *reference assemblies* on disk. The runtime being present is not
enough.

Install the **Developer Pack** for 4.8, then confirm this folder exists:

```
C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8
```

If the build later fails with **MSB3644** ("The reference assemblies for .NETFramework,
Version=v4.8 were not found"), this install is the missing piece.

> Do **not** "fix" that error by adding a `PackageReference` to a reference-assembly
> package. This repo is zero-dependency by rule, and the build must not need the
> internet.

### 3.3 Optional: Visual Studio

Not required. Visual Studio 2022 (Community) includes both pieces and gives you a
debugger with breakpoints and variable inspection, which is much nicer than
`Console.WriteLine` while learning. The repo builds fine without it.

---

## 4. Build and run

From the repo root:

```
dotnet build -c Release
```

or, the way releases are made:

```
build.cmd
```

`build.cmd` runs the same build, then deletes `.pdb`/`.config` side files and prints the
SHA-256 of the exe.

Run the app:

```
dist\NetTimeCheck.exe
```

or, during development:

```
dotnet run
```

`dotnet run` builds Debug and starts the exe. Note that a WinForms app has no console:
print statements go nowhere useful. Use a `MessageBox`, the grid, or a debugger.

### What the folders mean

| Folder | What it is | Do you commit it? |
|---|---|---|
| `src\` | Your C# source | yes |
| `bin\` | Build output (`bin\Debug\net48\...`) | no |
| `obj\` | Intermediate files: generated `AssemblyInfo`, caches | no |
| `dist\` | The deploy folder produced by `build.cmd` | no |

`bin` and `obj` are disposable. If a build behaves strangely after changing the
`.csproj`, delete both and rebuild. That is the .NET equivalent of "turn it off and on".

### Reading the build output

- `Build succeeded.` plus `0 Warning(s)` is the goal.
- This project sets `TreatWarningsAsErrors=true`, so a warning is a failed build. That is
  deliberate: an unused variable or an un-awaited task is usually a real bug.
- If you see `error CS...`, that is the C# compiler. `error MSB...` is MSBuild, the
  project/build system.

To create a *new* project rather than build this one, see
[Starting a new project from scratch](#15-starting-a-new-project-from-scratch).

---

## 5. Anatomy of the repo

| File | Read this to learn |
|---|---|
| `NetTimeCheck.csproj` | What a project file is: output type, target framework, settings |
| `NetTimeCheck.sln` | A solution: a container that groups projects (we have one) |
| `app.manifest` | Windows application metadata: no admin rights, DPI awareness |
| `build.cmd` | The release script, in plain batch |
| `src\Program.cs` | The entry point: how any .NET program starts |
| `src\MainForm.cs` | Building a GUI in code, and event wiring |
| `src\Scanner.cs` | Concurrency: many hosts at once, cancellation |
| `src\PingProbe.cs` | `System.Net.NetworkInformation.Ping` |
| `src\TcpProbe.cs` | Raw TCP connect with a timeout |
| `src\RemoteTod.cs` | Calling a Windows API from C# (P/Invoke) |
| `src\NtpClient.cs` | A network protocol implemented by hand (UDP) |
| `src\HostResult.cs` | Modelling data; status and confidence `enum`s |
| `src\HostFingerprint.cs` | Modelling evidence: simple properties, no behavior |
| `src\SystemClassifier.cs` | Pure rules: turning evidence into a label, no I/O |
| `src\SystemClassification.cs` | An immutable result object (label, confidence, evidence) |
| `src\PortScanProbe.cs` | Several TCP connects sharing one deadline |
| `src\NetBiosProbe.cs` | A binary UDP protocol built and parsed by hand |
| `src\SmbServerInfo.cs` | A second P/Invoke API and `SV_TYPE_*` role flags |
| `src\ArpProbe.cs` | MAC lookup and checking whether a host is on-link |
| `src\OuiVendorTable.cs` | A lookup table in code; why curated data beats downloads |
| `src\SubnetInput.cs` | Validating user input, and pure functions that build the host list |
| `src\DriftMath.cs` | Pure functions: no I/O, trivially checkable |
| `src\Logger.cs` | File I/O that must never break the app, and where app data belongs (one append-only log) |
| `src\HostNameStore.cs` | Hand-rolled JSON parsing without a package, atomic saves, and a pure parser/formatter pair |

Suggested reading order for a newcomer:
`Program.cs` -> `HostResult.cs` -> `PingProbe.cs` -> `DriftMath.cs` -> `Scanner.cs` ->
`MainForm.cs`. The P/Invoke file (`RemoteTod.cs`) and the NTP packet code are the most
"systems" parts; leave them for later.

---

## 6. `Program.cs`, line by line

The whole app starts at one method with a specific name and shape:

```csharp
public static class Program
{
    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}
```

- `static void Main()` — the entry point. The runtime looks for it. `WinExe` in the
  `.csproj` means "GUI app, no console window".
- `[STAThread]` — an **attribute**. It marks the starting thread as a single-threaded
  apartment, which Windows GUI and clipboard code require. Remove it and WinForms
  misbehaves in subtle ways. Every WinForms app has it.
- `Application.EnableVisualStyles()` — turns on the modern (themed) look for controls.
- `Application.SetCompatibleTextRenderingDefault(false)` — must be called before any
  control exists; picks the newer text rendering path.
- `Application.Run(form)` — starts the **message loop**. This call does not return until
  the main window closes. Windows sends your app events (clicks, repaints, timers), and
  the loop hands them to your event handlers. This is why a GUI program is structured
  nothing like a console program: your code is mostly callbacks, not a top-to-bottom
  script.

`Program.cs` is also where the safety net lives: a runtime version check with a friendly
message, and handlers for unhandled exceptions so the app reports a problem instead of
vanishing.

---

## 7. The C# you will actually use here

Small, real examples from this codebase. Nothing exotic.

**Namespaces and `using`** — a namespace groups types; `using` lets you write `Ping`
instead of `System.Net.NetworkInformation.Ping`.

```csharp
using System;
using System.Net.NetworkInformation;

namespace NetTimeCheck;
```

**Classes, fields, properties** — a class holds data plus behaviour. A private field is
`_camelCase`; a public property is `PascalCase`.

```csharp
private readonly int _timeoutMs = 1500;

public string Ip { get; set; }
public double? DriftSeconds { get; set; }
```

**Nullable value types** — `double?` means "a double, or nothing". Drift is unknown
until the time is retrieved, and `null` says so honestly. `.HasValue` and `.Value`, or
`drift ?? 0`, unwrap it. This is not the same as *nullable reference types*, which this
project disables.

**Enums** — a fixed set of named values beats magic strings:

```csharp
public enum HostStatus { Pending, Scanning, Ok, Drift, PingOnly, AccessDenied, Unreachable, Error }
```

**String interpolation** — `$"host {ip} took {ms} ms"`. Use `ToString("0.0")` or a format
specifier for rounding; `net48` does not have the newer `IFormattable` shorthand.

**Tuples** — returning two values without inventing a class:

```csharp
var (utc, offsetMinutes) = RemoteTod.Get(ip);
```

**Pattern matching and `is`** — used for status mapping and type checks. Keep it simple;
the C# 10 feature set is allowed, but not every feature is legal on `net48`.

**`try` / `catch` / `finally`** — every network call is wrapped. Rule in this repo: catch
a *specific* exception, turn it into a `HostStatus` plus a message for the grid, and never
swallow silently. `finally` is where handles, sockets, and unmanaged buffers get freed.

```csharp
try
{
    return PingOnce(ip);
}
catch (PingException ex)
{
    return HostResult.Failed(ip, ex.Message);
}
```

**`IDisposable` and `using`** — `Ping`, `TcpClient`, `UdpClient`, `Font`, `Pen` hold OS
resources. `using` guarantees they are released even when an exception fires.

**Generics and LINQ** — `List<HostResult>`, and things like
`results.Count(r => r.Status == HostStatus.Ok)`. LINQ is fine on `net48`; just do not
run a query over the whole grid inside a tight loop.

**`async` / `await` and `Task`** — available and preferred for new code. The scanner also
uses `ThreadPool` + `SemaphoreSlim` to bound concurrency. Both patterns appear; read
`Scanner.cs` to see why a semaphore is used (254 hosts must not become 254 simultaneous
sockets).

---

## 8. WinForms without a designer

This repo has **no designer files and no `.resx`**. The UI is written in C#:

```csharp
Button scan = new Button { Text = "Scan", AutoSize = true };
scan.Click += OnScanClicked;
Controls.Add(scan);
```

Why? Designer files are generated XML/C# that diff badly, hide what the form really
does, and are the usual source of merge conflicts. Code-only forms are reviewable and
build anywhere.

The pieces you need to know:

- **A `Form` is a window.** `Controls.Add(...)` puts child controls in it.
- **`Dock`** (fill the remaining space) and **`Anchor`** (stay attached to edges) handle
  resizing. `Dock = DockStyle.Fill` on the grid is what makes "resizable window, grid
  fills it" work.
- **Events are delegates.** `button.Click += handler;` subscribes; the signature is
  `void Handler(object sender, EventArgs e)`.
- **`DataGridView`** shows the 254 rows. It is not a spreadsheet; it is a list of rows
  bound to `HostResult` objects and repainted as results arrive.
- **`BeginInvoke`** — network work happens on background threads, but only the UI thread
  may touch controls. `BeginInvoke` posts a small piece of work back to the UI thread:

  ```csharp
  form.BeginInvoke((Action)(() => grid.InvalidateRow(index)));
  ```
- **Timers** — `System.Windows.Forms.Timer` ticks on the UI thread (used for the header
  clock and auto-repeat). `System.Threading.Timer` ticks on a pool thread. Do not mix
  them up; touching controls from the latter crashes or corrupts the UI.
- **DPI** — high-DPI support comes from `app.manifest` (`PerMonitorV2`). Use
  `AutoScaleMode.Dpi` and avoid hardcoded pixel sizes where possible.
  `Application.SetHighDpiMode(...)` looks tempting but **does not exist** on `net48`.

---

## 9. How the networking works

Nothing here needs a library.

- **ICMP** — `Ping.Send(ip, timeoutMs)`; check `Reply.Status == IPStatus.Success` and read
  `RoundtripTime`. Catch `PingException`. Always `Dispose()`.
- **TCP** — `TcpClient.BeginConnect(...)` plus `WaitHandle.WaitOne(2000)` gives a
  connect with a hard timeout. "Refused" and "timed out" both mean "not open" for our
  purposes.
- **UDP / NTP** — build a 48-byte packet, send to port 123, parse the transmit timestamp
  from bytes 40-47. The NTP epoch is 1900-01-01, not 1970 — a classic off-by-70-years
  bug if you copy the Unix epoch.
- **`net time` equivalent** — `NetRemoteTOD` in `netapi32.dll`, called from C# with
  **P/Invoke**:

  ```csharp
  [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
  private static extern int NetRemoteTOD(string server, out IntPtr buffer);
  ```

  The call returns a pointer to unmanaged memory; read it with
  `Marshal.PtrToStructure<T>` and **always** free it with `NetApiBufferFree` in a
  `finally`. This API can block for 20 s, so it runs on an abandoned background thread
  with a 5 s `Join`, not on your worker.

**Every remote call gets a hard timeout.** On a /24, some IPs are dead or firewalled, and
one unresponsive host must never stall the scan. This is the single most important
design rule in the app, and it is why the code looks slightly paranoid.

---

## 10. The threading rule that breaks everything

> Only the UI thread touches controls.

The scan runs on worker threads. A worker computes a `HostResult` and hands it to the UI
with `BeginInvoke`. It never writes `grid.Rows[i].Cells[j].Value` directly. If you break
this rule, you get random hangs, blank cells, or an `InvalidOperationException` about
cross-thread operations — and only sometimes, which makes it miserable to debug.

Related habits in this codebase:

- Shared counters use `Interlocked.Increment`, not `count++`.
- Stop is a `volatile` flag plus cancellation, never `Thread.Abort`.
- A work item has a top-level `try/catch` so nothing escapes into the thread pool.
- Keep the UI work per event tiny: update one row, then return.

---

## 11. What will not compile

`LangVersion` is 10, but the *runtime* is 4.8. Some modern syntax needs runtime types that
4.8 does not have, so it fails at compile time:

| Not allowed | Why |
|---|---|
| `^1`, `arr[..2]` (Index/Range) | needs `System.Index` / `System.Range` |
| `record` types | needs `IsExternalInit` for `init` accessors |
| `init` accessors | same |
| Default interface members | runtime feature |
| `System.Text.Json` | not in the framework |
| `Span<T>`-heavy code | limited support; not worth it here |
| `Application.SetHighDpiMode` | .NET Core 3.0+ only |
| `PackageReference` of any kind | project rule: zero dependencies |

If the compiler rejects something that looks like valid C# 10, this table is the first
place to look. The fix is usually a plain class, a normal getter, and an index variable.

---

## 12. Debugging and troubleshooting

**First, get a stack trace.** Unhandled exceptions are wired up in `Program.cs` to show
a message. If the app exits silently, you are probably looking at an exception thrown
before `Application.Run`.

**Common build errors**

| Message | Cause | Fix |
|---|---|---|
| `MSB3644` reference assemblies not found | Developer Pack missing | install the 4.8 Developer Pack |
| `CS0246` type or namespace not found | missing `using`, or an API that is not in 4.8 | add the `using`; check the section above |
| `CS0168` / `CS0219` warning | unused variable, and warnings are errors here | delete it, or use it |
| `NETSDK...` / NuGet restore error | something tried to download a package | you violated the zero-dependency rule |

**Debugging a single host.** Do not scan 254 hosts to test one idea. Call your probe
directly from a throwaway `Main`, or double-click one row once the grid exists. Test with
`127.0.0.1` (always up), your own gateway (up, probably no SMB), and one deliberately
wrong IP such as `200.200.200.250` (must go UNREACHABLE quickly).

**Debug vs Release.** Debug keeps symbols and disables optimizations. Release sets
`DebugType=none` and strips the `.pdb`, which is why `build.cmd` produces a single clean
file. A bug that only happens in Release is usually a threading race or a timing
assumption.

**Reading a hash.** `Get-FileHash dist\NetTimeCheck.exe -Algorithm SHA256` prints the
fingerprint of the exact bytes you are about to carry across the air gap. Operators
compare it with the published value.

---

## 13. A learning path through this repo

Do these in order. Each one is small, checkable, and teaches one .NET idea.

1. **Hello window.** Run the current `Program.cs`. Change the label text, rebuild with
   `dotnet build`, run `dist\NetTimeCheck.exe`. Learn the edit-build-run loop.
2. **Model first.** Write `HostResult.cs` and `HostStatus`. Create a few instances in
   `Main` and show them in a `MessageBox`. Learn classes, enums, nullable types.
3. **Ping.** Add `PingProbe`. Probe `127.0.0.1`, then a dead IP. Learn `Ping`, timeouts,
   `try/catch`, `IDisposable`.
4. **Pure math.** Add `DriftMath` and check it by hand with the numbers from
   `docs/TEST_PLAN.md` (U-05). Learn why pure functions are easy to verify.
5. **Fill a grid.** Pre-create 254 rows and fill them from a `List<HostResult>`. Learn
   `DataGridView`, data binding, column formatting.
6. **Go parallel.** Add `Scanner` with a semaphore and cancellation. Learn
   `SemaphoreSlim`, `CancellationToken`, `Interlocked`, `BeginInvoke`.
7. **Add a protocol.** Do `TcpProbe`, then `NtpClient`, then `RemoteTod`. Learn sockets,
   byte order, epochs, and P/Invoke.
8. **Ship it.** Run `build.cmd`, record the hash, and walk
   `docs/TEST_PLAN.md`. Learn what "done" means here.

Two habits worth forming now:

- **Build after every small step.** It is much easier to fix five lines than fifty.
- **Test the unhappy path.** The interesting behaviour of a network tool is what happens
  when nothing answers. A test that only passes on a healthy network proves little.

---

## 14. Glossary

| Term | Meaning |
|---|---|
| **assembly** | A compiled `.exe` or `.dll`. Ours is `NetTimeCheck.exe`. |
| **target framework** | The API set and runtime your app is built for: here `net48`. |
| **targeting pack** | The reference assemblies used at compile time for a framework. |
| **MSBuild** | The build engine behind `dotnet build`; reads the `.csproj`. |
| **SDK-style project** | The short modern `.csproj` format (no huge file lists). |
| **solution (`.sln`)** | A container for one or more projects. |
| **P/Invoke** | Calling a native Windows DLL (`netapi32.dll`) from C#. |
| **marshalling** | Converting between managed C# data and unmanaged memory. |
| **RTT** | Round-trip time; how long a request took to come back. |
| **drift** | Difference between the remote clock and the local clock. |
| **STA thread** | A thread set up for Windows GUI/COM work; required by WinForms. |
| **message loop** | The Windows event pump started by `Application.Run`. |
| **air gap** | A network with no connection to the internet, by design. |

---

## 15. Starting a new project from scratch

The experiments in `learn/` each get their own project and solution. Here is the whole
recipe, including the two gotchas that cost people an afternoon.

### 15.1 The three commands

From the `learn` folder:

```
dotnet new sln -n SimplePing
dotnet new console -n SimplePing
dotnet sln add SimplePing\SimplePing.csproj
```

Result:

```
learn\SimplePing\SimplePing.sln
learn\SimplePing\SimplePing.csproj
learn\SimplePing\Program.cs
```

If you write the `.csproj` yourself instead (as this repo does), the last two commands
are all you need:

```
mkdir learn\SimplePing
cd learn\SimplePing
dotnet new sln -n SimplePing
dotnet sln add .\SimplePing.csproj
```

`dotnet new sln` only creates an empty file; `dotnet sln add` records the project in it.
Nothing is moved or copied.

### 15.2 What a solution is, and is not

A `.sln` is a text file listing projects by **relative path**. It compiles nothing on its
own. A `.csproj` builds perfectly well with no solution at all, so why bother?

- Visual Studio: "Open solution" vs "open one project"; F5 and build work across all
  projects in it.
- One `dotnet build` compiles everything listed.
- Grouping: solution folders (like `learn` in the root `NetTimeCheck.sln`) keep
  experiments visually separate without moving files.

Both `.sln` and `.csproj` are plain text and belong in git. Edit the `.sln` with the
`dotnet sln` commands, not by hand — it is full of GUIDs.

### 15.3 The commands you will actually use

| Command | What it does |
|---|---|
| `dotnet new list` | list every installed template |
| `dotnet new sln -n Name` | empty `Name.sln` in the current folder (`-o` for another folder) |
| `dotnet new console -n Name` | console project: folder, `.csproj`, `Program.cs` |
| `dotnet new console -n Name --use-program-main` | same, but with an explicit `Program.Main` |
| `dotnet new gitignore` | generate a standard `.gitignore` for .NET |
| `dotnet sln list` | show the projects in the solution |
| `dotnet sln add <proj>` | add a project (`--in-root` skips the folder prompt) |
| `dotnet sln add <proj> -s learn` | add it inside a solution folder named `learn` |
| `dotnet sln remove <proj>` | remove it (the files stay on disk) |
| `dotnet build <file>` | build that exact `.sln` or `.csproj` |
| `dotnet run --project <dir>` | build and run that project |

### 15.4 Gotcha: the templates only know modern .NET

```
> dotnet new console -f net48
'net48' is not a valid value for -f. The possible values are:
   net8.0   - Target net8.0
```

The .NET 8 SDK templates target modern .NET only. So either scaffold normally and then
edit the `.csproj`, or write the six lines yourself. The settings this repo relies on:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net48</TargetFramework>
    <LangVersion>10.0</LangVersion>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

Use `Exe` for a console app, `WinExe` for a GUI app. Keep the other five: without
`TargetFramework` nothing builds at all, and without the rest you silently get different
compiler behaviour than the main project.

### 15.5 Gotcha: a missing `TargetFramework` reports badly

If `<TargetFramework>` is empty or absent, building the **project** says:

```
error NETSDK1013: The TargetFramework value '' was not recognized.
```

Building the **solution** says something much less helpful, and it does not name the
offending project:

```
error : Invalid framework identifier ''. [C:\...\NetTimeCheck.sln]
```

When you see that, build each project in the solution until one reports NETSDK1013.
That is the one to fix.

### 15.6 Gotcha: projects in a solution build together

A `.csproj` file does not care what solution it is in; the solution decides what gets
built. So:

- `dotnet build` at the repo root builds `NetTimeCheck.sln`, including any `learn/`
  project you added to it. A half-finished experiment then breaks the root build.
- `build.cmd` is unaffected: it names `NetTimeCheck.csproj` explicitly. The release path
  never depends on what is in `learn/`.
- In a folder that holds both `X.sln` and `X.csproj`, `dotnet build` builds the
  **solution**. Name the file if you want to be certain: `dotnet build X.csproj`.

### 15.7 Gotcha: top-level statements versus `Main`

The default console template generates top-level statements:

```csharp
Console.WriteLine("Hello, World!");
```

That is a `Main` in disguise. This repo writes a real `Program` class with `Main`, so
scaffold with `--use-program-main` or add the class yourself. Two entry points in one
project is **CS0017** ("more than one entry point"). Keep one `Main` per project, and
never put a console `Main` in `NetTimeCheck.csproj` — it is a `WinExe` with its own.

### 15.8 Checklist for a new `learn` project

1. `mkdir learn\Name`
2. `cd learn\Name` then `dotnet new sln -n Name`
3. Write `Name.csproj` with the six properties above (`Exe`, `net48`, C# 10, warnings as
   errors).
4. `dotnet sln add .\Name.csproj`
5. Write `Program.cs` (and further classes, one per file).
6. `dotnet build` — it must report `0 Warning(s) 0 Error(s)`.
7. `dotnet run --project . -- <args>` to try it.

`bin/` and `obj/` are already ignored by the repo's `.gitignore`, so a new project needs
no extra ignore rules.

### 15.9 Conventions in this repo

- One folder per experiment: `learn/<Name>/<Name>.csproj` plus `<Name>.sln`.
- Folder name, project name, and assembly name match. It makes the output path
  predictable: `learn\<Name>\bin\Debug\net48\<Name>.exe`.
- `learn/` is scratch space. It is never shipped, never part of `build.cmd`, and never
  part of the definition of done.
- A learn project may be added to the root solution under the `learn` solution folder
  (`dotnet sln add learn\<Name>\<Name>.csproj -s learn`), but only while it builds.

## 16. Where to go next

- Microsoft's C# guide and the .NET API browser (`learn.microsoft.com/dotnet`) — for
  `net48`, use the API browser's ".NET Framework 4.8" filter.
- WinForms documentation — controls, layout, `DataGridView`, high-DPI.
- `docs/ARCHITECTURE.md` — why this app is shaped the way it is.
- `docs/REQUIREMENTS.md` — what it must do, including the security rules.
- `docs/TEST_PLAN.md` — how correctness is demonstrated without a test runner.

Read a little, then change something small and rebuild. That loop is the whole job.
