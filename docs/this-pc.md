# This PC as a server

On a Mac, **Use This Mac** makes the computer a whole Servera of its own: a small Linux is set up in the background,
Servera is installed in it, and a project folder dropped on the window runs right there. It can be published to
everyone, and moved to a rented server later. The other way round, the Mac can join an installation as one more server
([Your own computer](https://github.com/servera-build/servera/blob/main/docs/guides/your-own-computer.md)).

This page is the plan for doing the same on Windows ([#3](https://github.com/servera-build/windows/issues/3)). **Nothing in
the app does it yet.** The helper is there, and can be [tried from a terminal](#trying-the-helper). What is called **tried**
below was tried by hand on a real PC: Windows 11 Home, WSL 2.7.3, Docker Desktop running beside it. The rest is put together from
the Mac's code, Microsoft's documentation and the reports of people who did. Where something turns out otherwise, correct it
here.

## The order

The guide for doing it by hand is there
([Your own computer](https://github.com/servera-build/servera/blob/main/docs/guides/your-own-computer.md)). Now, each as a pull
request of its own:

1. **What may be done and when:** `Servera.Core/Host`, with tests. It needs no WSL, so CI runs them.
2. **The helper,** `Servera.Host`: make, hold, look after, stop and remove. It does not install WSL yet, but says what to type.
3. **[The wall](#the-wall) and [the limits](#how-much-it-may-take).**
4. **[Joining](#joining-as-a-server)** as a server of another installation. Moving away comes after it.
5. **The screens,** once the frame ([#1](https://github.com/servera-build/windows/issues/1)) is there. **Publish** comes only
   after the wall was tried with a real Servera.

Before the first release, all of it is gone through once on WSL 3 too, since that is what a new PC gets.

## The way: WSL2

A Linux distribution of our own in WSL2, on every edition of Windows, Home included. Hyper-V is not on Home.

What the server needs from it is all there on paper: Ubuntu 24.04 or 26.04, systemd, WireGuard, nftables and iptables, and
Docker Engine inside. [Issue 255](https://github.com/servera-build/servera/issues/255) reports a whole installation
running in it.

| | On the Mac (Lima) | On Windows (WSL2) |
|---|---|---|
| Setting up | Part of the app | `wsl --install --no-distribution`: needs an administrator, and usually a restart. Where WSL is there already, it has to be 2.7.3 or newer, the oldest one that was tried (`wsl --version`, `wsl --update`); one that does not know `--version` is older |
| The Linux | A cloud image in a virtual machine of its own | Ubuntu's `.wsl` file, checked against its SHA-256 ([list](https://github.com/microsoft/WSL/blob/master/distributions/DistributionInfo.json)), as a distribution of our own: `wsl --install --from-file … --name Servera --location … --no-launch` |
| Hidden | Nothing to see | WSL makes a Start menu entry and a Terminal profile while it installs, unless `/etc/wsl-distribution.conf` in the `.wsl` file turns `[shortcut]` and `[windowsterminal]` off. Later is too late, so the helper repacks Ubuntu's file. It stays in `wsl --list` |
| Removing | `limactl delete` | `wsl --unregister`, which deletes everything at once and asks nothing |
| Staying on | The machine runs until it is stopped | **It stops about 15 seconds after the last Windows program lets go of it**, whatever runs inside |
| Processors, memory | For this machine | In `.wslconfig`, for all of the person's distributions together, and only after `wsl --shutdown`. Without touching it: [a slice of our own](#how-much-it-may-take) |
| Disk | For this machine | For this distribution (`--vhd-size`, `wsl --manage … --resize`) |
| Network | Its own | **Shared by all distributions**, Docker Desktop's too: ports, interfaces and firewall rules |
| The computer's files | Not in it | In it by default: `enabled=false` under `[automount]` and `[interop]` in `/etc/wsl.conf`, before anything is installed. Keep `systemd=true` under `[boot]` there. It counts after `wsl --terminate Servera` |

## What follows from that

- **Never go by the name.** The guide for doing it by hand calls that distribution `Servera` too, and its task as well. Ours is the
  one whose disk is in our folder, by Windows' own record. The helper refuses any other of that name, and leaves it alone. It looks
  before every call and not only at the start: a person may delete ours with `wsl --unregister` and make one by the guide after.
- **Hold it open.** A hidden `wsl.exe -d Servera --exec sleep infinity` that the helper keeps running holds this one
  distribution up. The setting `instanceIdleTimeout` would do it for all of the person's distributions: do not touch
  `.wslconfig` without asking.
- **Look after it.** Somebody's `wsl --shutdown` stops Servera too, and there are reports that WSL hangs or has no network after
  sleep ([WSL#12747](https://github.com/microsoft/WSL/issues/12747), [WSL#14005](https://github.com/microsoft/WSL/issues/14005)).
  See [Keeping it up](#keeping-it-up).
- **Ask it the right way.** What stands after `wsl.exe -d Servera --` goes through a shell first, which fills in every `$` too
  early. Hand a script over on the standard input, or use `--exec`. Tried: asked the wrong way, a whole installation answered
  like an empty Linux.
- **Never `wsl --shutdown`.** It stops the person's other distributions. `wsl --terminate Servera` ends ours, after Docker
  was stopped inside, so that databases close properly.
- **Ports.** Inside, Servera needs 80, 443 and 8080, and 8080 cannot be changed
  ([servera#254](https://github.com/servera-build/servera/issues/254)). Look whether they are free first and say what holds
  them. On the Mac, equal answers of `/healthz` inside and outside prove that the port is ours. Here they do not,
  as the Servera of another distribution would answer both: look whether our own `servera-server` container runs, and,
  once paired, whether `installation` in `http://127.0.0.1:8080/api/home` is the id the app knows.
- **No firewall from the installer.** It turns `ufw` on, whose rules would hold for the person's other distributions as well.
  Hence `--no-firewall` below.
- **The clock.** Ubuntu 24.04's `systemd-timesyncd` and WSL both set it, and it can run wrong
  ([WSL#42426](https://github.com/microsoft/WSL/issues/42426)). Turn the first one off in our distribution, as WSL does itself
  [from 3.1.0 on](https://github.com/microsoft/WSL/pull/42427).
- **No sparse disk.** WSL itself calls it experimental, and there are reports of damaged disks.
- **Signing out** of Windows ends WSL that was started from the desktop. Say it as it is: it runs while you are signed in and
  the PC is awake, as on the Mac.

## What the helper does

`ServeraHost.exe`, a program of its own beside the app, in C# and without a window. It is started at sign-in, so that closing
or updating the app does not stop the server. It cannot run from the app's own MSIX package, since an update of a package waits
for its programs or closes them.

- **Where it is.** Everything is in `%USERPROFILE%\.servera`: the helper, the distribution, its mark and the copy of its keys.
  Not in `AppData`: what a packaged program writes there is deleted with it, and tried, a task did not even see such a file.
- **Getting onto the PC.** The app brings it in its package, copies it to `%USERPROFILE%\.servera\host\<version>` and registers
  a task that starts it at sign-in. No administrator is needed. The task also starts it every minute, which does nothing while it
  runs: tried, the Task Scheduler does not restart a program that ended, whatever is set there. Linux stays up meanwhile.
- **Updating.** The new version starts beside the old one and holds the distribution open before the old one lets go, so the
  server does not stop.
- **Uninstalling the app** leaves the server and its data. The helper has its own entry in Windows' list of installed apps,
  which leads to the typed **Remove**.
- **Talking to the app.** A named pipe for the current user only. The Mac also checks the app's signature. That would add
  nothing here: every program of this user can run `wsl -d Servera -u root` anyway. The pipe belongs to the user, and not to the
  group of the administrators as .NET's `CurrentUserOnly` has it in a terminal opened as administrator: installing WSL sends
  people to such a terminal, and it has to hear the helper of the task.
- **Every user of the PC may have one.** The names of the pipe and of the task end with the user's SID: all users share one list
  of each, and `PC\anna` and `DOMAIN\anna` would be the same.
  Tried: a task that was made in a terminal opened as administrator could not be deleted by its own user, so it says itself that
  they may.

On the Mac it is `Host/` in [servera-build/ios](https://github.com/servera-build/ios), and
[mac.md](https://github.com/servera-build/ios/blob/main/docs/mac.md#a-whole-installation-on-this-mac) explains it. Two files
decide things without touching a machine, and are carried over to `Servera.Core/Host`:

- `HostProtocol.cs`: what the app may ask, and the status it reads.
- `HostRole.cs`: what the Linux is (a home, a server of another installation, one that is moving) and what may be done with it.

**Making an installation.** Every step looks whether it is done before it does it, so that a helper that was killed goes on:

1. Look at the PC: Windows 11, virtualization turned on, memory, disk, and who holds ports 80, 443 and 8080. What is missing is
   said before anything is changed.
2. WSL, if it is not there: `wsl --install --no-distribution`, with one question from Windows for an administrator, and usually a
   restart. The task goes on after signing in.
3. Download Linux and check it.
4. Close it before it first runs: our `/etc/wsl-distribution.conf` and `/etc/wsl.conf` go behind the last entry of the file, where
   they count, and everything before them stays as it is. Tried with Ubuntu's own: nothing in the Start menu or in Terminal, and
   no Windows drives and no Windows programs from the first start on. WSL leaves an empty folder in the Start menu, which the
   helper takes away at the end.
5. Make the distribution, and write a mark outside it, before it first runs, that says that it holds an installation.
6. Hold it open, set [the limit](#how-much-it-may-take) and put up [the wall](#the-wall).
7. As root inside, in a systemd unit, so that it outlives the call that started it. The unit does not hold the distribution
   open, so start the `sleep infinity` above first, and expect to find an installation that was cut off halfway:

   ```bash
   curl -fsSL https://get.servera.build -o servera-get.sh && bash servera-get.sh --private --no-firewall --node-name <name> --yes
   ```
8. Wait until our own `servera-server` runs and `http://127.0.0.1:8080/healthz` answers. By hand all of this took under two minutes.
9. The app reads `SERVERA_SETUP_TOKEN` from `/opt/servera/.env`, makes the owner's account with `POST /setup`, and pairs as with
   any other installation ([Signing in](porting.md#signing-in)). It keeps a copy of that file with the PC's secrets: without its
   keys the installation's backups cannot be opened.

The dashboard is then at port 8080, and an app at `http://<app>.localhost` through port 80.

**Removing.** The most dangerous button there is. Only when a person typed it; for an installation that is published, only after
it closed its addresses at Cloudflare; never while Servera is moving to another server; and only a distribution that has our mark
**and** lies in our folder by Windows' own record, never one that only has the name.

> **Moving away.** An installation can move from a computer to a rented server. Afterwards the Linux on the PC is a server of that
> installation, and no longer its home. A helper that does not know this waits for a dashboard that is gone, or deletes
> a server with data. The first version that makes installations has to follow it (`VMLook` in `HostRole.swift`,
> [ADR 0115](https://github.com/servera-build/servera/blob/main/docs/adr/0115-moving-the-home.md)).

### Joining as a server

`POST /nodes` with `{"name", "noPublicAddress": true}` answers with a `joinCommand`. The app hands it to the helper (`setUp`), which
makes the Linux as above, with its limit and its wall, and runs the command inside with `--no-firewall --yes` added at its end.
Nothing on the server side has to know that it is Windows
([A machine behind a router](https://github.com/servera-build/servera/blob/main/docs/guides/servers.md#a-machine-behind-a-router)).

- **No ports of the PC,** and no dashboard on it. What answers at port 8080 is somebody else's, so the helper does not ask there how
  a joined server is.
- **Only a command for a computer.** One for a server with a public address would ask for ports 80 and 443, and the other servers
  would call the PC where nothing of it answers. It is refused before anything is made (`HostJoin.cs`).
- **The command holds the server's token.** It is not kept, and no log or status shows it. In a terminal the helper asks for it,
  as arguments stay in the terminal's history.
- **Cut off in the middle.** The installer goes on without the helper. After a restart of the PC the server may be joined already,
  which its agent's log says. Otherwise the helper asks for the command again, and goes on in the same Linux.
- **Only in a Linux that it made for this.** An earlier one by that name with something in it is neither joined nor deleted.
- **Removing** deletes the Linux with the data of the services that still run there. First move them away and remove the server from
  the list in the dashboard: the helper cannot look there, and only says so.

### Trying the helper

`dotnet build Servera.slnx -p:Platform=x64`, then `ServeraHost.exe` in the folder it was built to. Without anything it says what it
can do. `serve` in one terminal is the helper; everything else asks it from another one, as the app will:

```powershell
ServeraHost install --disk 100
ServeraHost status
ServeraHost reach on
ServeraHost resize --memory 4
ServeraHost stop
ServeraHost remove
```

`ServeraHost join` makes the PC a server of an installation elsewhere instead, and asks for the command its dashboard shows.

Where a Servera is already, `--as Servera-Test` keeps the two apart: another distribution, in `%USERPROFILE%\.servera-test`. The
ports cannot be shared, and the helper refuses while they are taken.

**Only one of them may run at a time.** All distributions share the network and the tree of cgroups, and [the wall](#the-wall) and
[the slice](#how-much-it-may-take) have the same name in each. Two that run would replace each other's rules and limit, and stopping
one takes the wall from the other until its next look.

A debug build reads a `dev.json` in that folder, for trying all but Servera itself: `linux`, a `.wsl` file in the place of Ubuntu's;
`installer`, a command in the place of Servera's; `panelPort` and `appsPort`.

Tried like that, with a small Ubuntu and stand-ins for Docker and the installer: a helper ended while it made the Linux and while it
installed, and a Linux made by hand with the same name.

Tried with a whole Servera (v0.1.0-rc.56): serving two minutes after `install`, with a download that was cut off in between and went
on where it was. An app built from its repository and a PostgreSQL database were back with every row 7 seconds after a stop and a
start, and by themselves 38 seconds after `wsl --terminate`. The disk took 8 GB. After `remove` there is a small `state.json`, and
until WSL ends Servera's own `servera0` with its `SERVERA-` rules, which hold for the addresses of its mesh alone.

Tried as a server of a whole Servera (v0.1.0-rc.58) that ran on the same PC, closed off in a network of its own: joined 78 seconds
after `join`, with Ubuntu there already. An app moved to it answered at its address all the while, and a PostgreSQL database came
with every row, and went back. The app was there again 7 seconds after a start, and by itself 13 seconds after
`wsl --terminate`. A wrong address, a helper that was ended while it joined, and a Linux that was ended while it joined: each time
the same Linux was joined in the end.

**Not tried yet:** signing in to Windows with its task, a WSL that hangs, a PC on ARM, and joining with a code, as an installation
without a public address has it.

## The wall

On the Mac, a published app that is broken into reaches neither the Mac nor the network at home
([ADR 0114](https://github.com/servera-build/servera/blob/main/docs/adr/0114-apps-kept-from-the-mac-they-run-on.md)). Its rules
hold for everything that leaves the machine. Here they would also cut off the person's other distributions, since the network
is shared. So they hold only for what comes from the networks of Servera's Docker. They are a table of their own in nftables,
`servera_wall`, beside Docker's (`HostWall.cs`).

Tried from inside an app, with a whole Servera (v0.1.0-rc.58) that the helper had made:

| A connection to | An app, without | An app, with | Other distributions, with |
|---|---|---|---|
| the internet | yes | yes | yes |
| Windows | yes | **no** | yes |
| the PC's address at home | yes | **no** | yes |
| the router | yes | **no** | yes |
| a program of another distribution | yes | **no** | yes |

- **Which networks are Servera's, Docker says.** The rules go by the bridges of its networks, whatever addresses those have. A
  project's network that is newer than the last look is known by its address: Servera takes them from `10.128.0.0/9`. The mesh is
  the host's and stays outside: what may come over it, Servera's own rules say.
- **`docker0` too.** Servera installs the packages of functions there, and with them scripts of strangers. The Docker of another
  distribution has the same `docker0`, so containers that the person starts there without a network of their own are behind the
  wall as well, while Servera runs.
- **The PC's own networks, read from Windows.** The fixed list of private addresses is not enough. A VPN program had given the
  PC an address in `26.0.0.0/8`, and through it an app still reached Windows. With IPv6 every device at home has a public address.
  The helper adds the networks the PC is in, and looks every ten seconds whether they are others.
- **A rule for what arrives in Linux itself.** Without it an app reaches whatever another distribution listens on. Port 53 of
  WSL's name server, `10.255.255.254`, stays open: it is an address in Linux itself.
- **The installation this PC joined, when it is at home.** Servera's agent is behind the wall too, and has to reach it. So its address
  is open at its one port, for apps as well, as on the Mac. The helper looks every minute where that is. An address that the
  installation gave up after a move is closed again. On the internet it needs no opening, and what goes through the mesh does not
  come by the wall.
- **Before Docker.** A unit of systemd puts it up, which Docker's start waits for. `nft` comes with Docker, so the unit is there
  before the installer runs. Tried: an app that asked for the router ten times a second did not get through once, not while Docker
  restarted and not after a start.
- **Every minute again,** as on the Mac. When it does not stand, the helper says so.
- **The person can open it,** for a model or a database on the PC: `ServeraHost reach on`. It holds at once. After every start it is
  closed until the helper has opened it.
- **Taken away with Servera.** The rules would stay in the shared network after our distribution stops.

**When another Linux clears the rules.** All distributions share them, and one that runs `nft flush ruleset` clears them for all.
Ubuntu's and Debian's `nftables.service` does so when it is on, with the `/etc/nftables.conf` they come with. The wall is back
within the minute. Docker's own rules are not, and without them no app reaches the internet, although the dashboard still answers.
The helper sees that and says it. **Stop** and **Start** put everything back. In that other distribution,
`systemctl disable --now nftables` keeps it from happening again, or rules that clear only their own table.

**Before Publish.** The button is there only where the wall stands. Tried with a real Servera: an app, a build, a backup, a
restart of Docker, a stop and a start, a helper that was ended, and a VPN that went away: the wall had left out its network
nine seconds later. IPv6 was tried with networks made up inside Linux, as the PC had none from its provider: a home with public
and private addresses was closed, and the internet open. **Not tried yet:** the PC coming into a new network while Servera
runs, real IPv6, and networking set to `mirrored` in `.wslconfig`. And WSL
[is not a security boundary](https://github.com/microsoft/WSL/blob/master/doc/docs/technical-documentation/security.md) towards
Windows: whoever breaks out of an app's container has what the person's Windows account has. The screen says it for somebody who
does not know what WSL is: *An app that breaks out of Servera could reach your files. Publish only apps you trust.*

## How much it may take

Servera has a slice of its own in systemd, `servera.slice`, with a limit for memory and processors (`HostLimit.cs`). Docker puts
every container in it (`cgroup-parent`). Not on `system.slice`: tried on WSL 2.7.3, all distributions share one tree of cgroups, so
a limit there would hold for the others too. The dashboard shows the limit as the server's memory since
[servera#275](https://github.com/servera-build/servera/pull/275).

- **How much:** what the person gave it. Where they did not say, or WSL has no more than that, it is three quarters of what WSL
  has. The status says when Servera has less than it was given.
- **No swap.** It is WSL's, and shared as well. Tried with a limit of 300 MB: with swap, a program that wanted 900 MB got them all,
  739 MB of that on the disk, and another one in the slice had to wait for 0.8 seconds. Without, Linux ended it after 0.2 seconds
  and the other one noticed nothing.
- **Processors as a set** (`AllowedCPUs`), not as a share of their time. Programs see how many they have, and so does the dashboard.
- **Docker and containerd are in it too.** The files of the images they unpack stay in memory. After a first build, 3 GB of them
  were outside of the limit. In it, they make room for what runs. The memory of WSL can still fill up with files of others, and
  then it dropped a new connection from Windows now and then: its kernel did not find 512 KB in one piece.
- **Before Docker.** The installer leaves an `/etc/docker/daemon.json` alone that is there already. So the helper writes it first,
  with the installer's own four settings. When those change in `install.sh`, they have to change in `LinuxScripts.cs`.
- **Changed while it runs,** with `ServeraHost resize`. Nothing is restarted. Less than what is in use is refused, as Linux
  would end programs until the rest fits. The disk cannot be changed yet.

Tried with a whole Servera (v0.1.0-rc.58) and a limit of 2 GB: an app that took ever more was ended after two seconds. The dashboard
answered all the while, no other container was touched, and PostgreSQL had every row. Linux ends the program that has the most
memory, though, and that can be a database. Another distribution that reloaded its systemd, stopped and started did not change the
limit.

## Keeping it up

- **Every minute,** and at once after waking up: does the distribution run, what does it say it is (`LinuxLook`), does the
  dashboard answer, does the wall stand?
- **Every call of `wsl.exe` has a time limit.** One that hangs is not yet a server that hangs: while `/healthz` still answers,
  Linux is left alone, and the app only says that WSL does not answer. If it does not: `wsl --terminate Servera`, which is like
  pulling the plug, and start again. If that does not help, the app says that Windows has to restart.
- **Awake.** As on the Mac, it keeps the PC from sleeping by itself, unless the person turns that off. Here also while it is being
  set up: a setup that falls asleep may break off, and one that failed waits for the person. On a laptop on battery
  Windows [ends that by itself](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-powersetrequest) after a while.
- **Stop** is `systemctl poweroff` inside, about 20 seconds, so that databases close properly. Docker goes first, and then the
  bridges of its networks and their rules: they would stay in the network that all distributions share. Tried: every Servera gives
  its first project the same addresses, so the apps of the next one could not be reached. **Still open:** a Servera that was cut
  off (`wsl --terminate`) leaves them until WSL ends, and from outside they look like those of a Docker that is only idle.

What was tried ([servera#249](https://github.com/servera-build/servera/issues/249)):

| | |
|---|---|
| **Sleep,** 6 minutes, plugged in | Everything answered in the second the PC woke up. The clock was behind for 3 seconds. Not tried: hibernation, a whole night, on battery, and the older kind of sleep (S3) |
| **A restart of Windows** | Back about 20 seconds after signing in. It is not a clean stop: PostgreSQL recovered, and no row was missing. Whether the helper can ask Windows to wait is to be tried |
| **Before signing in** | Nothing runs. After a restart by Windows Update, Windows [signs the last person in by itself](https://learn.microsoft.com/windows-server/identity/ad-ds/manage/component-updates/winlogon-automatic-restart-sign-on--arso-) and locks the screen, unless that is turned off. This was only read |
| **Beside Docker Desktop** | Neither is in the way of the other. The ports are shared |
| **`.localhost`** | Works in browsers, over `127.0.0.1` and `::1` |

## Not in the first version

- **Starting before signing in.** It needs an administrator and a stored password
  ([WSL#9231](https://github.com/microsoft/WSL/issues/9231)).
- **Changing `.wslconfig`.** It is the person's, and holds for all their distributions.

Two things to watch, not to begin with: [WSL containers](https://learn.microsoft.com/windows/wsl/wsl-container), which have
limits of their own but no systemd, and QEMU with the Windows Hypervisor Platform, which would be a machine of its own as on
the Mac.
