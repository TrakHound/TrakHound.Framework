![TrakHound](images/trakhound-guide-header.png)

# TrakHound Instance Installation Guide

Oct 18, 2026 · Patrick Ritchie

## Contents

1. Overview
2. Requirements
3. Install as a Windows Service
    - 3.1 What Setup creates
4. Install in IIS
    - 4.1 Create the Application Pool
    - 4.2 Create the site
    - 4.3 Run the installer
    - 4.4 What Setup changes
5. Install on Linux
    - 5.1 Install with install.sh
    - 5.2 Build the Linux release from source
    - 5.3 Serve HTTPS with a reverse proxy
    - 5.4 Upgrading and uninstalling on Linux
6. First sign-in
    - 6.1 The set-admin command
    - 6.2 Containers and scripted installs
    - 6.3 Connecting to a TrakHound Package Manager
    - 6.4 The device-id command
    - 6.5 The trakhound command
    - 6.6 Scripting an Instance
7. Upgrading and converting
    - 7.1 Converting between hosting types
8. Silent installs
    - 8.1 Installing with a deployment
9. Uninstalling
10. Troubleshooting installation

## 1. Overview

The TrakHound Instance is a server application that runs your TrakHound packages (Apps, APIs, Workers, Services and Functions). This guide covers installing, upgrading, converting and uninstalling it. For using the Admin interface and configuring a running Instance, see the TrakHound Instance User Guide (`instance-user-guide.pdf`).

On Windows, one installer covers two hosting types. You choose between them on the installer's **Hosting** page:

| Hosting | Best for | How it runs |
| --- | --- | --- |
| Windows Service (default) | Most installs. One Instance per server, served on its own port | The service `TrakHound-Instance` runs the Instance with its built-in web server |
| IIS Application | Servers that already use IIS for TLS, shared ports 80/443 or host names | IIS runs the Instance in-process inside an IIS site you set up beforehand |

On Linux, a release archive with an install script installs the Instance as a systemd service (section 5).

## 2. Requirements

This section covers Windows. For Linux, see section 5. On Windows you need administrator rights and the .NET 10 runtime that matches your hosting type. The installer checks for the runtime and stops with a download link if it is missing.

| Requirement | Windows Service | IIS Application |
| --- | --- | --- |
| Operating system | 64-bit or 32-bit Windows. The installer picks the x64 or x86 build automatically | Windows with IIS installed |
| .NET runtime | ASP.NET Core Runtime 10.0, same architecture as Windows ([download](https://dotnet.microsoft.com/download/dotnet/10.0)) | ASP.NET Core **Hosting Bundle** 10.0 (includes the runtime and the IIS module) |
| IIS features | Not needed | **WebSocket Protocol** (required; the Admin interface and Apps use it). **Application Initialization** (recommended, so the Instance starts without waiting for a request) |
| Network | A free TCP port. Default **8472** | The IIS site's bindings (ex. 80/443) |
| Account | Administrator, to run the installer | Administrator, plus an Application Pool identity with Modify permission on the Instance folders |

Install the Hosting Bundle **after** IIS. If IIS was added later, run the Hosting Bundle installer again (Repair).

## 3. Install as a Windows Service

Run the installer (`trakhound-instance-<version>-install.exe`) as an administrator. Then go through these pages:

1. **Welcome** and **License**: read and accept the license.
2. **Hosting**: choose **Windows Service**.
3. **Install directory**: the default is `C:\Program Files\TrakHound\Instance`. This folder holds the program files only.
4. **Instance Port**: the HTTP port for the Admin interface, Apps and APIs. The default is **8472**. Setup warns you if another program already listens on that port. On an upgrade this page is skipped and the existing port is kept.
5. **Tasks**: choose what Setup should do. The defaults are below.
    - Create a Start Menu icon and a Desktop icon that open the Admin interface (on by default)
    - Start the service automatically on startup (on by default; uses Automatic, Delayed Start)
    - Start the service now (on by default)
    - Allow incoming connections to the port through Windows Firewall (off by default; turn on to reach the Instance from other computers)
6. **Default Packages** (new installs only): leave **Install the default packages and their configurations** ticked to install the packages listed on the page (ex. a Welcome page at `/` and the example packages), each with a configuration, as installing them from Packages in the Admin interface would. Untick it to start with an empty Instance. You can remove them later from Packages and Config. This page isn't shown on an upgrade, or when the Instance already has packages.
7. **Deployment** (optional): select a deployment file (`.thd`) to set up the Instance with specific configurations and packages, or leave it empty. Setup copies the file and the Instance installs it when it starts (section 8.1). On an upgrade this page starts empty, so nothing is installed unless you select a file.
8. **Ready**: check the install directory, data location, Admin address, service name, default packages and deployment file, then click **Install**.
9. **Finished**: Setup shows whether the service is running and the Admin address. Leave **Open TrakHound Admin** ticked to open it, then continue with section 6.

### 3.1 What Setup creates

| Item | Location or value |
| --- | --- |
| Program files | `C:\Program Files\TrakHound\Instance` |
| Configuration | `C:\ProgramData\TrakHound\Instance\config\default` |
| Packages | `C:\ProgramData\TrakHound\Instance\packages` |
| Volumes (package data) | `C:\ProgramData\TrakHound\Instance\volumes` |
| Variables (package values) | `C:\ProgramData\TrakHound\Instance\variables` |
| Logs | `C:\ProgramData\TrakHound\Instance\logs` |
| Windows Service | `TrakHound-Instance` (display name TrakHound Instance), runs as Local System, restarts automatically if it fails |

The ProgramData folder is restricted to SYSTEM and Administrators. The service finds it through environment variables set on the service (`TRAKHOUND_CONFIGURATION_PATH`, `TRAKHOUND_PACKAGE_PATH`, `TRAKHOUND_VOLUME_PATH`). Everything else the Instance writes goes in its data folder: the folder that holds the configuration folder (here `C:\ProgramData\TrakHound\Instance`), or the folder `TRAKHOUND_DATA_PATH` sets. That's the Variables (`variables`, or `TRAKHOUND_VARIABLE_PATH`), logs, backups (`backup`), startup deployments (`deployments`), temporary files (`_temp`) and copies of loaded packages (`_modules`). The program folder is only read. The installed deployment's information (`trakhound-deployment.json`) is kept in the configuration folder.

## 4. Install in IIS

Create the IIS site and Application Pool first, then run the installer into the site's physical path. The installer doesn't create sites or pools; it installs the files and sets the data paths in the site's `web.config`.

### 4.1 Create the Application Pool

The Instance is a long-running server, so the pool must never idle, recycle or overlap. In IIS Manager, add a pool for this Instance only, then set these values (Advanced Settings):

| Setting | Value | Why |
| --- | --- | --- |
| .NET CLR version | No Managed Code | ASP.NET Core doesn't use the .NET Framework CLR |
| Enable 32-Bit Applications | False (on 64-bit Windows) | Must match the installed x64 build |
| Start Mode | AlwaysRunning | Starts the pool with Windows |
| Idle Time-out (minutes) | 0 | The default 20 minutes would stop every Worker and Service when there is no web traffic |
| Regular Time Interval (recycling) | 0 | Prevents scheduled restarts |
| Disable Overlapped Recycle | True | Two copies of the Instance must never run at once |
| Shutdown Time Limit (seconds) | 90 or more | The Instance can take up to 60 seconds to stop |
| Load User Profile | True |  |

### 4.2 Create the site

1. Create a folder for the site, ex. `D:\Sites\TrakHound`.
2. Add a website that uses that folder and the new Application Pool, with the bindings you need (ex. `https` on 443 with your certificate).
3. In the site's Advanced Settings, set **Preload Enabled** to True (needs Application Initialization).
4. Give the pool identity (`IIS AppPool\<pool name>`) **Modify** permission on the site folder. The Instance writes configuration, packages, logs and temporary files there.

Host the Instance at the root of the site, not in a virtual directory or sub-application.

### 4.3 Run the installer

1. On the **Hosting** page, choose **IIS Application**.
2. On the directory page, select the site's physical path (ex. `D:\Sites\TrakHound`). Setup asks you to confirm if the folder has no `web.config`.
3. Setup skips the Port and Tasks pages; the site's bindings set the address.
4. On a new install, choose whether to install the default packages on the **Default Packages** page (section 3).
5. On the **Deployment** page, optionally select a deployment file (section 8.1).
6. Check the **Ready** page. It lists the folders the pool identity needs Modify permission on.
7. After installing, browse to the site (ex. `https://trakhound.example.com/_admin`). The Instance starts on the first request, or when the pool starts if Preload is enabled. Then continue with section 6.

### 4.4 What Setup changes

- **Files:** copied into the site folder. An existing `web.config` is kept; only its TrakHound paths change.
- **Data:** stored in `config`, `packages` and `volumes` inside the site folder, unless `web.config` already points elsewhere or an existing Windows Service's data is kept (section 7.1).
- **web.config:** Setup sets `TRAKHOUND_CONFIGURATION_PATH`, `TRAKHOUND_PACKAGE_PATH` and `TRAKHOUND_VOLUME_PATH` under `<aspNetCore><environmentVariables>`. The shipped file runs in-process, allows 5 minutes for startup and lifts IIS's 30 MB upload limit, so the Instance's own **Max Request Size** (256 MB by default, Settings > Interfaces) applies.
- **Windows Service:** if one is installed, Setup asks to stop and remove it (see section 7.1).

The separate Admin port (`adminHttpPort`) isn't available under IIS. Restrict `/_admin` with IIS IP and Domain Restrictions if the site is public.

## 5. Install on Linux

The Linux release is an archive for each architecture: `trakhound-instance-<version>-linux-x64.tar.gz` and `trakhound-instance-<version>-linux-arm64.tar.gz`. It includes the .NET runtime, so the server doesn't need .NET installed. Its `install.sh` script installs the Instance as a systemd service, and upgrades or uninstalls it. The Instance serves HTTP only, so use a reverse proxy for HTTPS (section 5.3).

You need:

- 64-bit Linux (x64 or Arm64) with systemd, and root access (`sudo`).
- ICU, from your distribution's `libicu` package (ex. `libicu74` on Ubuntu 24.04, `libicu72` on Debian 12, `libicu` on RHEL or Fedora). Most installs already have it; `install.sh` stops and says so if it's missing.
- A free TCP port. Default **8472**.
- Packages that run on Linux. A package that uses Windows-only features (ex. the Windows Registry) doesn't load.

`install.sh` uses these locations:

| Item | Location or value |
| --- | --- |
| Program files | `/opt/trakhound/instance` |
| Configuration | `/var/lib/trakhound/instance/config/default` |
| Packages | `/var/lib/trakhound/instance/packages` |
| Volumes (package data) | `/var/lib/trakhound/instance/volumes` |
| Logs | `/var/lib/trakhound/instance/logs`, and the systemd journal |
| Service | `trakhound-instance`, runs as the `trakhound` user, restarts automatically if it fails |

### 5.1 Install with install.sh

Download the archive for the server's architecture (`uname -m` shows `x86_64` for x64 or `aarch64` for Arm64), then extract it and run `install.sh`:

```
tar xzf trakhound-instance-<version>-linux-x64.tar.gz
sudo bash trakhound-instance/install.sh
```

`install.sh` then:

1. Checks that the archive matches the machine's architecture and that ICU is installed.
2. Creates the `trakhound` system user, which can't sign in.
3. Copies the program files to `/opt/trakhound/instance`, adds the `trakhound` command (`/usr/local/bin/trakhound`, section 6.5) and creates the data folder. Only the `trakhound` user can open the data folder. On Windows the keys that protect sign-in cookies are encrypted for the machine, but on Linux they're stored unencrypted in `config/default/.local/data-protection`. The Instance also limits that folder, the key for encrypted configuration values (`config/.secretkey`) and the admin account file (`.user`) to the service user when it starts. The program folder is owned by `root` and read-only to the `trakhound` user, since the Instance writes its logs, temporary files and backups in the data folder.
4. Asks for the admin username and password, if no account exists and you run it in a terminal. It creates the account with `trakhound set-admin` (section 6.1).
5. Installs the `trakhound-instance` systemd service, enables it so it starts with the system, and starts it. The service tells systemd when the Instance has finished starting, so `install.sh` waits until it's ready.

It ends with the Admin interface address. Then continue with section 6.

| Option | What it does |
| --- | --- |
| `--port <port>` | HTTP port. New installs only; an upgrade keeps the configured port. Default **8472** |
| `--admin-user <name>` | Creates an Owner admin account, or sets the password of the account with that username. The password is asked for, or read from the first line of standard input when input is redirected |
| `--admin-password-file <file>` | Reads the admin password from the first line of a file (with `--admin-user`) |
| `--deployment <file.thd>` | A deployment to install when the Instance starts (section 8.1) |
| `--no-start` | Installs without starting the service |
| `--uninstall` | Removes the service and the program files, and keeps the data (section 5.4) |
| `--purge` | With `--uninstall`, also deletes the data and the `trakhound` user |

Example: an unattended install on port 9000, with the admin account and a deployment:

```
sudo bash trakhound-instance/install.sh --port 9000 --admin-user admin --admin-password-file /root/trakhound-admin.txt --deployment site-a-1.0.0.thd
```

To reach the Instance from other computers, open the port in the firewall (ex. `sudo ufw allow 8472/tcp`, or `sudo firewall-cmd --permanent --add-port=8472/tcp` followed by `sudo firewall-cmd --reload`). Skip this if you use a reverse proxy.

To check on the service, run `systemctl status trakhound-instance`. To follow its output, run `journalctl -u trakhound-instance -f`.

`install.sh` replaces `/etc/systemd/system/trakhound-instance.service` on every install and upgrade. To change a service setting (ex. add an environment variable such as `TRAKHOUND_DEPLOYMENT_PATH`), run `sudo systemctl edit trakhound-instance`. It keeps your change in a separate file that upgrades don't replace.

### 5.2 Build the Linux release from source

To build the files in the archive yourself, publish the Instance from the repository folder with the .NET 10 SDK. It can run on Windows or Linux.

```
dotnet publish instances/TrakHound.Instance/TrakHound.Instance.csproj -c Release -f net10.0 -r linux-x64 --self-contained true -o publish/trakhound-instance
```

Use `-r linux-arm64` for Arm64 servers. The folder includes `install.sh` and `trakhound-instance.service`. Copy it to the server (ex. with `scp` or `rsync`) and run `sudo bash trakhound-instance/install.sh` from the folder that contains it.

### 5.3 Serve HTTPS with a reverse proxy

To serve HTTPS, or ports 80 and 443, put a reverse proxy such as nginx, Apache or Caddy in front of the Instance.

1. In the Admin interface, open Config > Settings > Interfaces and set **HTTP Address** to `127.0.0.1` (`httpAddress` in `instance.config.yaml`), then restart the Instance. The Instance then accepts connections only from the proxy on the same server.
2. In the same section, under Reverse Proxy, add `127.0.0.1` to **Trusted Proxies** (`trustedProxies` in `instance.config.yaml`) and save. See below.
3. Configure the proxy to forward the whole site to `http://127.0.0.1:8472`, with the `X-Forwarded-For` and `X-Forwarded-Proto` headers. Host the Instance at the root of the site, not under a path.
4. Allow WebSockets. The Admin interface and Apps use them, and their connections stay open for as long as a page is open.
5. Lift the proxy's upload limit. Package and deployment uploads can be large.

Example for nginx:

```
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 443 ssl;
    server_name trakhound.example.com;

    ssl_certificate     /etc/ssl/certs/trakhound.example.com.crt;
    ssl_certificate_key /etc/ssl/private/trakhound.example.com.key;

    client_max_body_size 0;

    location / {
        proxy_pass http://127.0.0.1:8472;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_read_timeout 1h;
    }
}
```

Behind a proxy, every request reaches the Instance from the proxy's address. **Trusted Proxies** tells the Instance which addresses are your proxies. For requests from them, it takes the client's address from `X-Forwarded-For` and the scheme (`https`) from `X-Forwarded-Proto`. The client's address is then used in logs, the **HTTP Requests** list, Rate Limits, and the check that Module Tokens come from the same server. Without it, the Instance treats every client as the proxy: anonymous Rate Limits count all clients together, and Module Tokens are accepted from any client that has one.

- List only your own proxies. Each entry is an IP Address (ex. `127.0.0.1`) or Network (ex. `10.0.0.0/8`). Any client at a listed address can set its own address.
- With more than one proxy in a row (ex. a load balancer and nginx), list all of them. The Instance reads `X-Forwarded-For` from the right and stops at the first address that isn't a Trusted Proxy, so an address a client adds to the header itself is never used.
- Changes apply when saved. Entries that aren't an address or network are ignored, with a warning on the Settings page and in the log.
- With the Admin interface limited to **Allowed Addresses** (User Guide, section 3.2), set Trusted Proxies first. Without them, the proxy's address is checked, and a proxy on the same computer counts as loopback, which is always allowed.

For Docker, the repository's `docker/compose/https` folder runs the Instance behind Caddy with Docker Compose, with Caddy's address already in Trusted Proxies.

### 5.4 Upgrading and uninstalling on Linux

To upgrade, extract the new version's archive and run its `install.sh`, the same way as a new install. It stops the service, replaces the program files and the service file, and starts it again. The configuration, packages, volumes, port and admin account are kept.

```
tar xzf trakhound-instance-<version>-linux-x64.tar.gz
sudo bash trakhound-instance/install.sh
```

To uninstall, run `install.sh` with `--uninstall`. It stops and removes the service and the program files, and keeps the data in `/var/lib/trakhound/instance` for a later install. Add `--purge` to also delete the data and the `trakhound` user.

```
sudo bash trakhound-instance/install.sh --uninstall
```

## 6. First sign-in

The first admin account is created on the machine the Instance runs on, never in the browser, so whoever reaches a new Instance first can't claim it. There are no default credentials. The username and password must each be at least 4 characters. This account is an **Owner**: it can do everything, and it adds the other admin accounts and chooses their roles on Security > **Admin Accounts** (User Guide, section 2.7.3).

1. Create the first admin account:
    - **Windows installer** (Windows Service or IIS): enter the account on the **Admin Account** page and Setup creates it with `set-admin` (required for a new install; on an upgrade the page is skipped if an account exists). For a silent install, pass `/ADMINUSER=` with `/ADMINPASSWORDFILE=` (first line of the file) or `/ADMINPASSWORD=`.
    - **Linux**: `install.sh` asks for the account when you run it in a terminal, or takes `--admin-user` (section 5.1).
    - **Any other install**, or to get back in later when no Owner can sign in: run `trakhound set-admin` (section 6.1).
    - **Containers**: set `TRAKHOUND_ADMIN_USERNAME` and `TRAKHOUND_ADMIN_PASSWORD_FILE` (section 6.2). Without them, a new container creates `admin` with a generated password and shows it once in the container's output.
2. Open the Admin interface: `http://localhost:8472/_admin` for a Windows Service or Linux (use your port if you changed it), or `/_admin` on the IIS site or behind your reverse proxy. If no account exists yet, the page says how to create one.
3. Sign in with that account. Sessions last 7 days and survive restarts.

### 6.1 The set-admin command

`set-admin` creates an Owner admin account. With the username of an account that already exists, it sets that account's password, enables it and makes it an Owner (ex. to reset a forgotten password when no Owner can sign in). The other accounts aren't changed. It asks for the password twice, or reads it from the first line of standard input when input is redirected, so the password isn't kept in the command line or shell history. It's a `trakhound` command (section 6.5), so it finds the configuration folder of the installed Instance by itself.

```
trakhound set-admin <username> [--profile <id>] [--configuration-path <path>]
```

- The command prints the folder it wrote to (`security/admins` in the configuration profile folder). It takes effect within a few seconds, even while the Instance is running, and setting the password of an existing account signs out that account's sessions.
- `--configuration-path` and `--profile` pick another configuration folder or profile (section 6.5).

Windows Service (from an administrator prompt, in the program folder):

```
cd "C:\Program Files\TrakHound\Instance"
.\trakhound set-admin admin
```

Linux:

```
sudo trakhound set-admin admin
```

Docker:

```
docker exec -it <container> trakhound set-admin admin
```

### 6.2 Containers and scripted installs

When the Instance starts with no admin account, it creates the first one (an Owner) from these environment variables:

| Variable | Value |
| --- | --- |
| `TRAKHOUND_ADMIN_USERNAME` | The admin username |
| `TRAKHOUND_ADMIN_PASSWORD_FILE` | A file whose first line is the password (ex. a Docker secret, `/run/secrets/trakhound_admin_password`). The file is read, not changed or deleted |

They're ignored once any admin account exists, so changing them doesn't change the account; use Security > Admin Accounts or `set-admin` for that. A password in an environment variable itself isn't supported, since it's visible to anyone who can inspect the process or container. If the account can't be created (ex. the file is missing), the reason is logged and shown as a notification.

In a container (`DOTNET_RUNNING_IN_CONTAINER=true`, which the .NET images set) with neither variable set, the Instance creates the first account itself, so trying the Docker image needs no setup: an Owner named `admin` with a generated password, shown once in the container's output (ex. `docker logs`, or the **Logs** tab in Docker Desktop):

```
==================================================================
 TrakHound Admin Account created

   Username : admin
   Password : k7mq-2xpz
```

- Sign in with it, then change the password in Security > **Admin Accounts**. A notification in the Admin interface reminds you.
- The password is random for each new volume, so there are still no default credentials. It's written only to the container's output, not to the Instance's log history, which other admins can read. Anyone who can read the container's output can already control the container.
- It's shown once. If it's lost, set a new one with `set-admin` in the container (`docker exec -it <container> trakhound set-admin admin`).
- Set `TRAKHOUND_ADMIN_GENERATE=false` to turn it off, and create the account with `set-admin` instead. Setting one of the two variables above also turns it off, and a mistake in them is reported rather than replaced by a generated password.
- Installed Instances (Windows, Linux) don't generate one, since Setup creates the account.

In a container, also set `TRAKHOUND_DEVICE_ID` to a stable value (ex. the deployment's name) before requesting licenses. Licenses are issued for the Device ID, which otherwise comes from the container's hostname, and that changes whenever the container is recreated (ex. to update the image). Keep the configuration, packages, volumes and variables on a volume (the Docker image keeps them all in `/var/lib/trakhound/instance`).

To give the Instance the same name as its container (ex. from a script that creates containers), set `TRAKHOUND_INSTANCE_NAME`, and `TRAKHOUND_INSTANCE_DESCRIPTION` for its description. The container can't read its own Docker name, so pass it in: `docker run -d --name line2 -e TRAKHOUND_INSTANCE_NAME=line2 -e "TRAKHOUND_INSTANCE_DESCRIPTION=Line 2 cell controller" ... trakhound/instance`. The container's entrypoint sets the **Name** and **Description** settings to reference the variables (`${env:TRAKHOUND_INSTANCE_NAME}`), so the Instance reads them each time it starts, and Settings > **General** shows that they come from a variable. While a variable is set, it replaces the setting each time the container starts. When it's removed, the setting is removed too, so the Instance shows its ID and no description again. Any Instance can reference variables this way, not just a container (Settings, the **Variable** button).

The Docker image installs its default packages when it starts with no packages (a new volume), as the Windows installer does on a new install: the Welcome App at `/` and the API Explorer it uses at `/api-explorer`, each with a configuration. To start without them (ex. in production), set `TRAKHOUND_DEFAULT_PACKAGES=false`, the equivalent of the installer's `/DEFAULTPACKAGES=no`. It's only read while the package folder is empty, so it doesn't remove packages from an existing volume. Remove those from Packages and Config.

The Docker Compose examples in the repository's `docker/compose` folder set these up: `docker-compose.yml` for running an Instance, and `docker-compose.dev.yml` for developing packages, with a name and port for each Instance. Its README covers the commands and variables. The image itself is defined in the repository's `docker` folder, whose README lists its variables, and `docker/Dockerfile.source` builds it from source.

For developing packages, use the `trakhound/instance-dev` image, which is this image with `TRAKHOUND_DEV_PACKAGES=true` set (or set it on `trakhound/instance`). The container then serves the Dev Package Server (`TrakHound.Packages.Dev.Api`, included in the image) at `/packages`, and adds a `Development` package source for the Instance itself (first in the list, ID `dev`, organization `Dev`), so packages pushed to it are listed in Packages > **Browse**:

```powershell
docker run -d -p 127.0.0.1:8472:8472 trakhound/instance-dev
th packages push ./out/Contoso.Hello-0.0.1-dev.1.thp -s http://localhost:8472 --organization Dev
```

A project created from the TrakHound templates publishes there with its `local` Publish Target, so it doesn't need the `th packages push` options (see the developer guide, section 2.5).

It also adds a Security Profile, `dev-system-information`, that makes the System Information the Welcome page shows public: `system:api-catalog`, `system:instance`, `system:api-information` and `system:modules`. A request through a Docker port mapping comes from another machine, so without it the Welcome page can't show what is installed. A Profile without an Identity Provider allows every operation on its Resources, so it only has these read-only ones: Apps, Functions and Services still need a Profile of your own or Unprotected Remote Access (Settings > Interfaces).

Anyone who can reach the port can upload packages to it without signing in. They can't install them, but a package with a higher version than an installed one is offered as an update, so publish the port on `127.0.0.1` as above, so only this machine can reach it. To require a token for uploads instead (ex. on a shared network), also set `TRAKHOUND_DEV_UPLOAD_TOKEN` to a long random value (at least 16 characters, ex. from `openssl rand -hex 24`), and set `TRAKHOUND_API_TOKEN` to the same value where you run `th packages push`. The token is read from the environment each time the Instance starts, and isn't written to the volume.

Both are checked on each start: without them (or with a token that's too short), the Dev Package Server's configuration, the `Development` package source and the `dev-system-information` Security Profile are removed, so it's only served (and listed) while they're set. `trakhound/instance-dev` has `TRAKHOUND_DEV_PACKAGES` set, so set it to `false` there to turn it off. The package and the packages pushed to it stay on the volume. Don't use `trakhound/instance-dev`, or set them, in production. The developer guide (section 2.5) covers the workflow.

Next, install packages and add configurations: see the TrakHound Instance User Guide. To script them, use the `trakhound` command (section 6.5): `trakhound config` adds and changes configurations and variables, `trakhound settings set` changes the Instance settings (ex. the HTTP port), and `trakhound config validate` checks the result. `trakhound packages install` installs packages, and `trakhound licenses add` adds licenses.

### 6.3 Connecting to a TrakHound Package Manager

If your organization runs a TrakHound Package Manager, register the Instance there to get the feed URL and an access token. Then, in Packages > Sources, **Add Source** with that URL as the Base URL and the token as the Access Token, and tick **TrakHound Package Manager**. The Instance then only sees the packages approved for it, reports its installed packages to the Package Manager (at startup, after changes, and every 6 hours unless `packageInventoryReportInterval` is changed), and trusts the publishers the Package Manager verified. To refuse any package the Package Manager hasn't approved (ex. one copied onto the Instance by hand), set `packageVerification` to `RequireApproval`, then confirm the pinned server key in Security > Trusted Publishers. See the User Guide, sections 2.4, 3.7 and 3.7.1.

The source is kept in `remotes.config.yaml` in the configuration profile folder, so a scripted install can write it there:

```yaml
remotes:
- id: package-manager
  name: Contoso Package Manager
  baseUrl: https://pm.contoso.com/trakhound/package-manager/api/feed
  organization: Contoso
  accessTokenCode: <token>
  packageManager: true
```

### 6.4 The device-id command

Licenses are issued for a Device ID. On an Instance without the Admin interface (ex. a device with no screen), `device-id` shows it, so you can request a license for that device:

```
trakhound device-id [--json]
```

- It writes the Device ID alone to standard output, so a script can read it (ex. `id=$(trakhound device-id)`), and where it came from to standard error.
- `--json` writes one object instead : `deviceId`, `source` (`machineName` or `variable`), `machineName`, `container` and `warning`.
- The Device ID comes from the machine name, so renaming the device changes it and its licenses no longer apply. In a container it comes from `TRAKHOUND_DEVICE_ID` (TrakHound Instance User Guide, section 2.8), and the command says why when the variable is ignored.
- The Instance also shows the Device ID when it starts and writes it to its log.

### 6.5 The trakhound command

The Instance's program is also its command line tool, so scripts can set up and change an Instance without the Admin interface. Each install puts it where a script can run it as `trakhound`:

| Install | How to run it |
| --- | --- |
| Windows Service or IIS | `trakhound.cmd` in the program folder (ex. `C:\Program Files\TrakHound\Instance`). Run it from there, or add the folder to `PATH`. Use an administrator prompt, since only administrators can open the data folder |
| Linux | `/usr/local/bin/trakhound`, added by `install.sh`. Run it with `sudo`: it runs as the `trakhound` user, so the files it writes stay readable by the service |
| Docker | `trakhound` in the image, ex. `docker exec <container> trakhound config list` |

The commands work on the Instance's files, so they work whether the Instance is running or not. A running Instance picks up a changed configuration, package, security or license file within a few seconds; the output says when a change (ex. a setting or a deployment) waits for a restart.

| Command | What it does |
| --- | --- |
| `trakhound` or `trakhound run` | Runs the Instance (what the service runs) |
| `trakhound start\|stop\|restart` | Starts, stops or restarts the running Instance's runtime (its Apps, APIs, Functions, Workers and Services), as the Admin interface's **Restart** does. The process keeps running, with the Admin interface and System API, so settings it reads when it starts (ex. ports) need the service restarted |
| `trakhound set-admin <username>` | Creates an Owner admin account, or resets one (section 6.1) |
| `trakhound device-id` | Shows the Device ID licenses are issued for (section 6.4) |
| `trakhound config list\|get\|add\|set\|remove\|validate` | Lists, prints (as YAML), adds, changes, removes and validates configurations. `add` reads a YAML file, the format `get` prints |
| `trakhound app-extensions list\|add\|enable\|disable\|remove` | Manages the Apps a host App mounts under its route (User Guide, section 2.5), with the same checks as the Admin interface. Removing the host's configuration removes its extensions |
| `trakhound config variables\|set-variable\|remove-variable` | Lists, adds or changes, and removes the configuration profile's variables |
| `trakhound settings list\|get\|set` | Reads and changes the Instance settings (`instance.config.yaml`) |
| `trakhound logs settings\|get\|set\|maintenance` | Reads and changes the log history settings (`logs.config.yaml`, User Guide section 3.3). `maintenance` applies the retention and archive settings now in the running Instance |
| `trakhound sources list\|add\|set\|remove` | Manages the package sources (`remotes.config.yaml`). `--token` reads the Access Token from standard input |
| `trakhound trust list\|add\|remove` | Lists and changes the publishers whose package signatures the Instance trusts |
| `trakhound trust pinned-keys\|clear-pinned-key` | Lists and clears the server keys pinned for TrakHound Package Managers (User Guide, section 3.7.1) |
| `trakhound admins list\|add\|set\|password\|sign-out\|remove` | Manages the Admin Accounts (User Guide, section 2.7.3) |
| `trakhound admin-roles list\|get\|add\|remove` | Manages the Admin Roles added to the built in ones. `add` reads a YAML file |
| `trakhound users list\|add\|set\|password\|sign-out\|remove\|settings` | Manages the Users of the built in Users identity provider and its sign in page (User Guide, section 2.7.2) |
| `trakhound api-keys list\|add\|revoke` | Issues and revokes API Keys. `add` writes the key once, alone on standard output |
| `trakhound security profiles list\|get\|add\|remove` | Manages the Security Profiles. `add` reads a YAML file, the format `get` prints |
| `trakhound packages list\|install\|uninstall\|revert\|clean\|verify\|conformance` | Installs packages from a package source or a `.thp` file, with the same signature checks and approvals as the Admin interface (User Guide, section 3.7). `install --configure` also adds each package's default configuration. `conformance` shows how each package follows the framework's design, and exits with 1 if one doesn't conform and gives no reason (User Guide, section 3.8) |
| `trakhound deployments install\|export\|backups\|restore\|remove-backup` | Installs a deployment file (`.thd`), creates one from this Instance, and restores the backups an install makes (User Guide, section 2.6) |
| `trakhound workspaces list\|create\|remove\|devices\|set-device\|remove-device\|licenses\|import-licenses\|remove-license\|export` | Manages the Deployment Workspaces and exports them, one file or one per device (`--devices`). Change a workspace's configurations and settings with `--workspace <id>` on `config` and `settings` |
| `trakhound licenses list\|add\|import\|remove\|renew\|set-description\|assign\|unassign` | Manages the Instance's licenses. A license code must be for this device's ID (`trakhound device-id`) or any device |

**Commands that act on the running Instance.** `start`, `stop`, `restart`, `logs maintenance`, and `deployments install` and `restore` on a running Instance, call the Instance's System API. Each time the Instance starts, it writes its local URL and a new control token to `.local/control.json` in its configuration profile folder, readable only by the account it runs as, and deletes it when it stops. The commands read that file, so they need no API Key, but they must run as that account (an administrator prompt on Windows, `sudo` on Linux) on the same machine. The Instance only accepts the token from the same machine, and only for these actions. Whoever can read the file can already change the Instance's security files, so the token gives them nothing more. While the Instance is starting or stopping (ex. right after its service starts), these commands wait for it, up to 60 seconds (`TRAKHOUND_CONTROL_WAIT` sets the seconds). A stopped Instance fails at once.

`trakhound help` lists them, and `trakhound help <group> <command>` (or `--help` after a command) shows a command's parameters and an example.

**Finding the Instance's files.** Each command finds the configuration folder the same way the Instance does, from the first of these that's set:

1. The option: `--configuration-path` (and `--profile`, and `--package-path`, `--data-path`, `--volume-path` or `--variable-path` where a command uses them).
2. The environment variable in the shell: `TRAKHOUND_CONFIGURATION_PATH`, `TRAKHOUND_CONFIGURATION_PROFILE`, `TRAKHOUND_PACKAGE_PATH`, `TRAKHOUND_DATA_PATH`, `TRAKHOUND_VOLUME_PATH`, `TRAKHOUND_VARIABLE_PATH`.
3. The same variables of the installed service that runs this program: the Windows Service's environment, the IIS site's `web.config`, or the `trakhound-instance` systemd service (including `systemctl edit` changes).
4. The defaults: `config` and `packages` in the program folder, and the `default` profile.

So on a Windows Service, IIS, Linux or Docker install, `trakhound config list` works on the installed Instance's configuration without any options.

**For scripts.** Results go to standard output, and errors and progress to standard error. The exit code is `0` on success, `1` when the command failed, and `2` when the command line is wrong (ex. an unknown option). A command reads a password from standard input when input is redirected, and never prompts otherwise. The `list` commands take `--json`.

```powershell
trakhound settings set httpPort 8080
trakhound packages install Contoso.Collector --configure
trakhound licenses import .\licenses.json
trakhound config set-variable dbHost sql01
trakhound config set worker line1-collector --property packageId=Contoso.Collector --property packageVersion='*' --param interval=5000
trakhound config validate
```

Securing a new Instance from a script (Linux, with the passwords in files only root can read):

```bash
sudo trakhound set-admin owner < /root/owner-password
sudo trakhound admins add ops --role packages < /root/ops-password
sudo trakhound users add operator1 --role operators < /root/operator1-password
sudo trakhound security profiles add ./hmi.config.yaml
key=$(sudo trakhound api-keys add line1-collector --role collectors --days 365)
```

`hmi.config.yaml` is a Security Profile, the format `trakhound security profiles get <id>` prints:

```yaml
id: hmi
providerId: users
assignments:
- id: hmi-operators
  resourceId: app:hmi:*
  roles: [operators]
  permissions: [read]
```

Configuration values:

- `config set` changes parameters (`--param name=value`, `--remove-param name`) and properties (`--property name=value`, with lists comma separated). It creates the configuration if it doesn't exist. Properties that hold objects (ex. a router's routes, a zone's rules, an MCP server's Apis) can't be set this way: write the configuration as a YAML file and use `config add <category> <file>`.
- Secret parameters and variables (ex. `password`, `apiKey`) are encrypted when they're saved, with the key in the configuration folder's `.secretkey`, which is created if it doesn't exist.
- `config validate` exits with `1` if it finds errors: duplicate IDs, a package that isn't installed or has no matching version, a router or group that isn't configured, a variable that isn't defined, a value that can't be decrypted, and invalid ports in `instance.config.yaml`.
- Set `packageVersion` as well as `packageId`: the Instance doesn't load a configuration without a version. Use `*` for the latest installed version.
- A value typed on the command line is kept in the shell history, so for a secret, use a variable that reads an environment variable of the Instance (ex. `trakhound config set-variable dbPassword '${env:DB_PASSWORD}'`). Variables are read when the Instance starts, so restart it after changing them.
- Setting names for `settings` are the keys in `instance.config.yaml` (ex. `httpPort`). Use `.` for nested settings (ex. `rateLimits.api.permitLimit`) and commas for lists (ex. `trakhound settings set trustedProxies 127.0.0.1,10.0.0.0/8`). If the file doesn't exist yet, `set` creates it with the defaults, and `get` and `list` show them. A setting can reference a variable: `trakhound settings set httpPort '${port}'` writes the reference (with a warning if the variable isn't defined), `get` prints it, and setting a value replaces it. Changing one setting keeps the references of the others. Each `set` copies the file to the `backup` folder in the Instance's data folder first (pass `--data-path` if the Instance runs with one). A running Instance applies most settings within a few seconds; the output says when a setting (ex. a port, `basePath`, `packageVerification` or `metrics`) waits for a restart.
- `logs set` changes `logs.config.yaml`. The retention settings apply at the next maintenance run, and `provider`, `path` and the levels after a restart.
- A running Instance applies a change to the package sources within a few seconds, and syncs with a TrakHound Package Manager source right away.
- `config remove group <id>` takes the group's modules out of it first, as the Admin interface does. `config add` and `config set` refuse an MCP server ID the Instance uses for its own routes (ex. `metrics`).

Packages, deployments and licenses:

- `packages install <id>` downloads from the first package source (`--source <id>` picks another, `-v` a version) and installs the package's dependencies. `packages install <file.thp>` installs a file. A package the Instance's verification mode refuses isn't installed, and the reason is printed. `--configure` adds the package's default configuration, and `--group <id>` puts it in a group.
- `packages uninstall <id>` takes `--version <version>` or `--all`. A version that a configuration (or the profile) uses isn't removed without `--force`. On Windows, a package a running Instance has loaded may not be removable until it stops; the command says so. `packages clean` removes the versions nothing uses (`--dry-run` lists them), and `packages revert <id>` goes back to the version before the latest.
- `deployments install <file.thd>` backs up the files it replaces (`--no-backup` to skip) and is refused for a file that's already installed (`--force` to install it again). When the Instance is running, it stops the Instance's runtime, installs the file and starts it again, as Deploy > Install does (it's started again when the install fails too). `--no-restart` copies the file to the Instance's deployments folder instead, to be installed when the service next starts. `deployments restore <id>` puts a backup back the same way.
- `deployments export <profileId> <version>` creates a deployment from this Instance, as Deploy > Create does: `--profiles`, `--category`, `--packages used|all|none`, `--volume` and `--variables` pick what's included, and secrets are left out unless `--include-secrets` is set.
- Workspaces are kept in the data folder (`workspaces`), so `--workspace` needs `--data-path` if the Instance runs with one. `workspaces set-device <id> <label> --device-id <id> --variable name=value` adds or changes a device; a secret variable is encrypted with the Instance's key. `workspaces export <id> <version> --devices` writes one deployment per device, each with its device ID, its licenses and its variable values. Packages that aren't installed here are downloaded from the package source.
- `licenses import <file>` adds the licenses in a license file (as downloaded from TrakHound Cloud) and skips the ones for other devices. `licenses list` masks the license codes unless `--show-codes` is set. `licenses assign <code> <assignmentId>` assigns a license as the Licenses page's Assignments do.

### 6.6 Scripting an Instance

Everything the Admin interface changes can also be done with the `trakhound` command (section 6.5) or the System API, so an Instance can be set up with no one signing in. A setup script usually installs the Instance, creates the first admin account, then adds packages, configurations, settings, security and API Keys, and checks the result. These examples set up the same Instance on each platform: a Worker from the `MyCompany.Collector` package, an MQTT Service, the Instance's name, and an API Key for a collector on another machine.

- Each command returns exit code 0 when it worked, 1 when it failed (with the reason on standard error) and 2 when the command line is wrong, so a script can stop at the first error: `set -e` in bash, and a check of `$LASTEXITCODE` in PowerShell (Windows PowerShell doesn't stop on a failed program, even with `$ErrorActionPreference = "Stop"`, so the example below checks it in a function).
- Passwords and tokens (`set-admin`, `users password`, `sources --token`) are read from standard input, so they don't end up in shell history. For a secret configuration value, use a variable that reads an environment variable of the Instance (section 6.5) instead of typing the value.
- The `list` commands take `--json` for output a script can read, and `api-keys add` and `device-id` write only the key or the ID to standard output.
- Changes are applied by the running Instance within a few seconds. `trakhound restart` applies the ones that wait for a restart (the output says which). Settings the process reads when it starts, such as the HTTP port, need the service restarted.
- For the same setup on many machines, set it up once and export it as a deployment (`trakhound deployments export`, or a workspace with `trakhound workspaces export --devices` for values that differ per machine), then install that with the Instance (section 8.1).

The Security Profile file (`collector.config.yaml`) gives the `collector` Role access to the Instance's Services; `trakhound security profiles get <id>` prints the format.

Windows (PowerShell, as an administrator):

```powershell
# Runs trakhound and stops the script when it fails (passing on any input, ex. a password)
function Invoke-TrakHound {
    $input | trakhound @args
    if ($LASTEXITCODE -ne 0) { throw "trakhound $args failed (exit code $LASTEXITCODE)" }
}

.\trakhound-instance-<version>-install.exe /VERYSILENT /SUPPRESSMSGBOXES /HOSTING=Service /DEFAULTPACKAGES=no /TASKS="autostart,startservice,firewall" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Setup failed (exit code $LASTEXITCODE)" }
$env:PATH += ";C:\Program Files\TrakHound\Instance"

Get-Content C:\Setup\admin-password.txt | Invoke-TrakHound set-admin admin
Invoke-TrakHound settings set name "Line 1"
Invoke-TrakHound packages install MyCompany.Collector
Invoke-TrakHound packages install TrakHound.Mqtt.Service --configure
Invoke-TrakHound config set worker line1-collector --property packageId=MyCompany.Collector --property packageVersion=* --param interval=5000
Invoke-TrakHound config validate
Invoke-TrakHound security profiles add C:\Setup\collector.config.yaml
Invoke-TrakHound api-keys add line1-collector --role collector --days 365 > C:\Setup\line1-collector.key
Invoke-TrakHound restart
```

Docker (the admin password comes from a Docker secret, section 6.2):

```bash
set -e
docker run -d --name line1 -p 8472:8472 -v line1-data:/var/lib/trakhound/instance \
  -e TRAKHOUND_ADMIN_USERNAME=admin -e TRAKHOUND_ADMIN_PASSWORD_FILE=/run/secrets/admin-password \
  -e TRAKHOUND_INSTANCE_NAME=line1 -e TRAKHOUND_DEVICE_ID=line1 -e TRAKHOUND_DEFAULT_PACKAGES=false \
  -v ./admin-password.txt:/run/secrets/admin-password:ro trakhound/instance

docker exec line1 trakhound packages install MyCompany.Collector
docker exec line1 trakhound packages install TrakHound.Mqtt.Service --configure
docker exec line1 trakhound config set worker line1-collector --property packageId=MyCompany.Collector --property packageVersion=* --param interval=5000
docker exec line1 trakhound config validate
docker cp collector.config.yaml line1:/tmp/collector.config.yaml
docker exec line1 trakhound security profiles add /tmp/collector.config.yaml
docker exec line1 trakhound api-keys add line1-collector --role collector --days 365 > line1-collector.key
docker exec line1 trakhound restart
```

Linux:

```bash
set -e
tar xzf trakhound-instance-<version>-linux-x64.tar.gz
sudo bash trakhound-instance/install.sh --admin-user admin --admin-password-file /root/trakhound-admin.txt

sudo trakhound settings set name "Line 1"
sudo trakhound packages install MyCompany.Collector
sudo trakhound packages install TrakHound.Mqtt.Service --configure
sudo trakhound config set worker line1-collector --property packageId=MyCompany.Collector --property packageVersion=* --param interval=5000
sudo trakhound config validate
sudo trakhound security profiles add ./collector.config.yaml
sudo trakhound api-keys add line1-collector --role collector --days 365 > line1-collector.key
sudo trakhound restart
```

Keep the API Key file somewhere only the collector's account can read: the key can't be shown again. Later changes work the same way, ex. `trakhound deployments install site-a-1.1.0.thd`, which stops the Instance's runtime while it installs, and `trakhound packages install MyCompany.Collector --version 1.2.0`.

## 7. Upgrading and converting

To upgrade, run the newer installer. Setup pre-selects the current hosting type and install directory, keeps your configuration, packages and volumes, and keeps the existing port.

| Hosting | What Setup does during an upgrade |
| --- | --- |
| Windows Service | Stops the service (waits up to 60 seconds), replaces the files, then starts it again if **Start the service now** is ticked |
| IIS Application | Adds `app_offline.htm` to the site so IIS stops the Instance (waits up to 90 seconds), replaces the files, then removes it. The Instance starts on the next request |

### 7.1 Converting between hosting types

Select the other option on the **Hosting** page. If the Instance has run with the previous hosting type, the configuration, packages and volumes stay where they are and the new hosting type is pointed at them. If it never ran (ex. a Windows Service that was installed but never started), the new hosting type uses its own default data folders: the site folder for IIS, `C:\ProgramData\TrakHound\Instance` for the Windows Service.

**Windows Service to IIS**

1. Set up the IIS site and pool as described in section 4.
2. Run the installer, choose **IIS Application** and confirm that the service will be removed.
3. Select the site's physical path.
4. If the service had run, the site's `web.config` points to the existing data in `C:\ProgramData\TrakHound\Instance`. Give the pool identity **Modify** permission on that folder; by default only SYSTEM and Administrators can open it.

**IIS to Windows Service**

1. Run the installer, choose **Windows Service** and confirm.
2. Setup takes the IIS site offline with `app_offline.htm` and leaves it offline, so IIS doesn't run a second copy of the Instance against the same data.
3. If the Instance had run under IIS, the service uses the data paths from the site's `web.config`.
4. Afterwards, remove the site and Application Pool from IIS.

If you pick a different install directory while converting, the previous directory's program files are not deleted. The **Ready** page lists the folder left behind.

## 8. Silent installs

The installer accepts command-line options for unattended installs. Run it from an administrator prompt.

| Option | What it does |
| --- | --- |
| `/VERYSILENT` | No wizard and no progress window (`/SILENT` shows progress only) |
| `/SUPPRESSMSGBOXES` | Answers message boxes with their default |
| `/HOSTING=Service` or `/HOSTING=IIS` | Hosting type. Default: the installed version's, or Service |
| `/DIR="path"` | Install directory (the IIS site's physical path for IIS) |
| `/PORT=8472` | HTTP port. New Windows Service installs only; upgrades keep the configured port |
| `/TASKS="..."` | Tasks to run, comma-separated: `startmenuicon`, `desktopicon`, `autostart`, `startservice`, `firewall`. Tasks not listed are off |
| `/LOG="path"` | Writes a Setup log to the file (Setup also logs to `%TEMP%` by default) |
| `/DEFAULTPACKAGES=no` | Don't install the default packages. New installs install them (with their configurations) unless this is set |
| `/DEPLOYMENT="path"` | A deployment file (`.thd`) to install. Setup copies it to the `deployments` folder in the Instance's data folder, and the Instance installs it when it starts (see below) |

Example: a Windows Service on port 9000, started automatically, with a firewall rule:

```
trakhound-instance-<version>-install.exe /VERYSILENT /SUPPRESSMSGBOXES /HOSTING=Service /PORT=9000 /TASKS="autostart,startservice,firewall"
```

Example: install into an existing IIS site:

```
trakhound-instance-<version>-install.exe /VERYSILENT /SUPPRESSMSGBOXES /HOSTING=IIS /DIR="D:\Sites\TrakHound"
```

### 8.1 Installing with a deployment

To set up an Instance with specific configurations and packages, create a deployment on an Instance that is already set up (Deploy > Create in the Admin interface, or `trakhound deployments export` on that Instance) and select it on the installer's **Deployment** page, or pass it to Setup with `/DEPLOYMENT`:

```
trakhound-instance-<version>-install.exe /VERYSILENT /SUPPRESSMSGBOXES /HOSTING=Service /TASKS="autostart,startservice,firewall" /DEPLOYMENT="C:\Setup\site-a-1.0.0.thd"
```

- Setup only copies the file (to `deployments` in the data folder), so the original can be moved or deleted after Setup finishes. The Instance installs it the next time it starts, before it reads its configuration, so a deployment that includes the Instance Settings can also change the port and other settings.
- The Instance backs up first. If the install fails, it restores the backup and starts without the deployment. A notification in the Admin interface shows the result either way.
- Each file is installed once, so passing the same file again on an upgrade doesn't overwrite changes made since. A new version of the deployment is installed.
- On IIS, the Instance installs the file on the site's first request after Setup. The Application Pool identity needs Modify permission on the install directory (see section 4).
- Deployments created without Include Secrets don't carry admin accounts. The first account comes from Setup, or from `set-admin` (section 6).

Create startup deployments without Include Secrets, and use Variables for values that differ per site. See "Installing a deployment at startup" in the TrakHound Instance User Guide.

## 9. Uninstalling

This section covers Windows. For Linux, see section 5.4.

Open **Settings > Apps > Installed apps**, find **TrakHound Instance** and choose **Uninstall**.

1. Setup asks whether to also delete the Instance data (configuration, packages and volumes) and lists the folders. Choose **No** to keep them for a later reinstall.
2. **Windows Service:** Setup stops and removes the service and its firewall rule, then removes the program files.
3. **IIS Application:** Setup takes the site offline with `app_offline.htm` and removes the program files. The IIS site and Application Pool stay; remove them in IIS Manager.

## 10. Troubleshooting installation

Start with the Setup log in `%TEMP%` (`Setup Log <date> #<n>.txt`), the Instance's `logs` folder (in its data folder, `C:\ProgramData\TrakHound\Instance\logs` for a new install), and Windows Event Viewer (Windows Logs > Application and System). On Linux, start with `systemctl status trakhound-instance` and `journalctl -u trakhound-instance`. For problems with a running Instance, see the troubleshooting section of the TrakHound Instance User Guide.

| Problem | What to do |
| --- | --- |
| Windows says the installer "could be a virus or potentially unwanted software" and blocks it | Microsoft Defender flagged the download. In Windows Security, open Virus & threat protection > Protection history, select the TrakHound entry and choose **Actions > Allow on device**, then download it again. Report the threat name to TrakHound |
| "Windows protected your PC" (SmartScreen) | Click **More info**, then **Run anyway** |
| Setup says the ASP.NET Core Runtime or Hosting Bundle is required | Install the 10.0 version from the link Setup offers, then run Setup again. Windows Service needs the runtime for your Windows architecture; IIS needs the Hosting Bundle |
| Setup warns that the port is in use | Another program listens on that port. Choose another port, or stop that program. To see which program, run netstat -ano in a command prompt and look up the PID of the line for your port in Task Manager (Details tab) |
| The service installs but doesn't start | Read the error Setup shows, then the Instance logs and Event Viewer. Common causes: the port is in use, or `instance.config.yaml` has an error |
| Admin page doesn't open from another computer | Turn on the firewall task (or add an inbound rule for the port), and check `httpAddress` isn't `127.0.0.1` |
| IIS: HTTP Error 500.19 | IIS can't read `web.config`. Install the ASP.NET Core Hosting Bundle (Repair it if IIS was added after it) |
| IIS: HTTP Error 500.30 or 500.31 | The Instance failed to start or can't find the runtime. Check the Hosting Bundle version, Event Viewer, and that the pool identity has Modify permission on the site and data folders |
| IIS: Admin pages load but don't respond | Install the IIS **WebSocket Protocol** feature |
| IIS: Workers stop after a while | The Application Pool is idling or recycling. Set Idle Time-out and Regular Time Interval to 0, and Start Mode to AlwaysRunning (section 4.1) |
| IIS: site shows "being updated" after Setup finished | Delete `app_offline.htm` from the site folder (left there on purpose after converting to the Windows Service or uninstalling) |
| Linux: the service fails with `status=203/EXEC` | systemd can't run the program. Run `install.sh` again to restore the program files, and check `ExecStart` if you changed it with `systemctl edit` |
| Linux: `install.sh` says "ICU was not found" | Install your distribution's `libicu` package (section 5), then run `install.sh` again |
| Linux: `install.sh` says the release "isn't built for this machine" | Download the archive for the server's architecture: `linux-x64` for `x86_64`, `linux-arm64` for `aarch64` |
| Linux: the service fails with "Access to the path is denied" | The `trakhound` user can't write to a folder, ex. after files were copied in by hand. Run `install.sh` again; it resets the owner of the program and data folders |
| Linux: `systemctl status` shows **activating** and then a timeout | The Instance didn't report that it started within `TimeoutStartSec` (5 minutes). Check `journalctl -u trakhound-instance` for errors |
| Behind a reverse proxy, logs show the proxy's address instead of the client's | Add the proxy's address to **Trusted Proxies**, and check that the proxy sends `X-Forwarded-For` (section 5.3) |
| Linux: Admin pages load behind the proxy but don't respond | The proxy doesn't pass WebSockets. Set the `Upgrade` and `Connection` headers (section 5.3) |
