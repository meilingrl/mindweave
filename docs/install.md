# Installing Mindweave

This page explains how to install Mindweave 1.0.0 from GitHub, keep it up to date, and remove it.

Mindweave is downloaded from the [Releases page](https://github.com/meilingrl/mindweave/releases) of its GitHub repository. There are builds for macOS and Windows. There is no Linux build.

## 1. System requirements

| | macOS | Windows |
| --- | --- | --- |
| System | macOS 15 or later, on Apple silicon (M1 or newer) | Windows 11, x64 (Windows 10 is not tested) |
| .NET | Not needed: the app carries its own runtime | Not needed: the app carries its own runtime |
| Starting at login | With the app in a folder such as Applications | Mindweave.exe started from its own folder |

You also need a model service. Mindweave does not come with one. It works with:

- a service that speaks Chat Completions, Responses (OpenAI) or Messages (Anthropic), with its address, a model name and an API key;
- or a model server on your own computer, such as Ollama, which needs no key.

Without a model you can still open Mindweave and read what is already there. You cannot ask questions until a model is connected.

**Linux.** There is no Linux build of 1.0.0. On Linux, Mindweave has no safe place to keep API keys yet, and it does not store them anywhere weaker instead.

## 2. Download

1. Open the [Releases page](https://github.com/meilingrl/mindweave/releases).
2. Under the latest release, open **Assets**.
3. Download the file for your system: `Mindweave-<version>-macos-arm64.zip` or `Mindweave-<version>-windows-x64.zip`.
4. To check the download, also download `SHA256SUMS.txt`. In the folder holding both, run `shasum -a 256 -c SHA256SUMS.txt --ignore-missing` on macOS, or `Get-FileHash Mindweave-<version>-windows-x64.zip` in PowerShell on Windows and compare the result with its line in the file.

Download Mindweave only from this page. The steps below ask you to tell your system that you trust the download. That trust is only as good as the place the file came from.

## 3. macOS

### 3.1 Install

1. Open the downloaded file in Finder. It unpacks to `Mindweave.app`. Unpack it with Finder, not with the `unzip` command: `unzip` breaks the app's signature.
2. Drag `Mindweave.app` into the **Applications** folder.
3. Open it from Applications, not from Downloads. If you open a downloaded app where it was unpacked, without moving it in Finder, macOS runs it from a temporary, read-only place. Starting at login and system permissions then attach to the wrong copy.

### 3.2 Why macOS blocks it

The macOS build of Mindweave 1.0.0 is signed with Mindweave's own certificate, which Apple does not know. It is not signed with an Apple Developer ID and is not notarized by Apple. When you open an app like this after downloading it, macOS refuses at first. It says that it cannot verify that Mindweave is free of malware, with the buttons **Done** and **Move to Trash**.

This is macOS's check for every downloaded app from a developer it cannot identify. It does not mean macOS found something wrong in Mindweave.

### 3.3 Open it the first time

1. Double-click Mindweave in Applications. macOS shows the message above. Click **Done**.
2. Open **System Settings › Privacy & Security**.
3. Scroll down to **Security**. A line says that Mindweave was blocked. Click **Open Anyway**. This button appears only for about an hour after step 1; if it is gone, do step 1 again.
4. macOS asks once more. Click **Open Anyway**, then confirm with your Mac's password or Touch ID. That password goes to macOS, not to Mindweave.
5. Mindweave opens. From now on it opens like any other app.

**From Terminal, instead of the steps above:**

```bash
xattr -dr com.apple.quarantine /Applications/Mindweave.app
```

This removes the "downloaded from the internet" mark from the app. macOS then skips the check it makes the first time a downloaded app opens, including its scan for known malware. This is not the same as **Open Anyway**: with **Open Anyway**, macOS still makes that scan, and you only accept that the app is not notarized. Use the command only if you are comfortable with Terminal.

**If macOS says Mindweave "is damaged and can't be opened":** this message has no **Open Anyway**. macOS shows it when the app's signature does not match its contents. Do not keep that copy. Download Mindweave again from the Releases page. If the new copy says the same, the command above opens it, with the cost described in §3.4.

### 3.4 What these steps mean for your safety

- **What you skip.** Notarization means Apple has scanned an app for known malware and knows who signed it. Mindweave has neither. With **Open Anyway** you decide that you trust this download yourself. The Terminal command gives up more: macOS does not scan this copy for known malware when it first opens.
- **What still protects you.** The exception is for this one copy of Mindweave. Every app you download later is checked as before, and so is every new version of Mindweave.
- **What Mindweave can do once open.** It runs as an ordinary app with your user's rights. It never asks for an administrator password. It reads selected text or takes pictures of the screen only if you allow it (§3.5).
- **Where your content goes.** Your questions go to the model services you connect. Content goes elsewhere only if you turn on web search or add an MCP server. Everything else stays on your Mac (§7).
- **When to stop.** If the file did not come from the Releases page, or you are unsure, do not open it.

### 3.5 Permissions for quoting from other apps

Quoting from other apps is optional. It needs two macOS permissions, which you give in **System Settings › Privacy & Security**:

| Permission in Mindweave | macOS list | What it allows |
| --- | --- | --- |
| Read selected text (读取选中的文字) | Accessibility (on newer macOS, Device Control and Data Access) | Reading the text you select, only when you press the shortcut |
| Take pictures of the screen (截取屏幕区域) | Screen & System Audio Recording | Taking only the rectangle you drag |

**Settings › Quoting** (设置 › 引用) in Mindweave shows whether each one is allowed. After you allow screen pictures, quit Mindweave from the menu bar and open it again; macOS applies it only after Mindweave restarts.

## 4. Windows

### 4.1 What the download is

The Windows build is a folder with `Mindweave.exe` and the files it needs, including its own .NET runtime. There is no installer. Mindweave runs from wherever you put the folder, and it adds nothing to the Start menu or to **Apps › Installed apps** by itself.

### 4.2 Install

1. Right-click the downloaded file and choose **Extract All…**. Do not run Mindweave from inside the compressed file.
2. Move the extracted folder to where you keep programs, for example a `Programs` folder in your user folder. Keep the folder whole: `Mindweave.exe` needs the files beside it.
3. Double-click `Mindweave.exe`. To start it more easily, right-click it and pin it to Start or to the taskbar.

### 4.3 SmartScreen

`Mindweave.exe` is not signed with a code-signing certificate. The first time you start it, Windows may show **Windows protected your PC**.

1. Click **More info**. The publisher shows as unknown.
2. Click **Run anyway**.

Windows remembers this for this copy. A new version may ask again.

If **Smart App Control** is on, Windows may block Mindweave with no **Run anyway** button. Smart App Control allows no exception for a single app. So you have two choices:

- Leave Smart App Control on. Mindweave then cannot run on this computer.
- Turn it off in **Windows Security › App & browser control › Smart App Control settings**. It then stops checking every app, not only Mindweave. SmartScreen and Microsoft Defender still protect you. Windows may not let you turn Smart App Control on again without resetting Windows, so read what Windows says before you turn it off.

### 4.4 What this means for your safety

As on macOS: **Run anyway** means you trust this download yourself, because Windows cannot tell who made it. Download Mindweave only from the Releases page. Once started, Mindweave runs with your user's rights and never asks for administrator rights.

## 5. First start

1. A short introduction explains Mindweave.
2. **Connect a model** (连接一个模型): enter the service address, the model and the API key. You can choose **Set up later** (稍后设置) and do it in **Settings › Model connection** (设置 › 模型连接).
3. **Create a workspace** (建一个主题工作区) for your first topic.

The interface starts in English. You can switch it to 简体中文 in the introduction, or later under **Settings › Appearance › Language** (设置 › 外观 › 语言).

Your API key is kept only in the system's key store: the macOS keychain, or Windows Credential Manager. Mindweave's own data holds only a reference to it. If the key store cannot be used, asking fails with a clear message; the key is never written to a file instead.

Only one Mindweave runs at a time. Opening it again brings the open window to the front.

## 6. Updating

Mindweave does not check for new versions. New versions are on the [Releases page](https://github.com/meilingrl/mindweave/releases). The version you have is shown at the bottom of Settings.

1. **Quit Mindweave.** Closing its window does not quit it. It keeps running in the menu bar (macOS) or in the taskbar's notification area (Windows). Choose **Quit** (退出) from that item.
2. **Optional: keep a copy of your content.** Click the workspace switcher, the current workspace's name at the top of the sidebar. In its list, choose **Back up to a file…** (备份到文件…). To bring the content back later, choose **Import…** (导入…) in the same list.
3. **Replace the app.**
   - macOS: drag the new `Mindweave.app` into Applications and choose **Replace**. Then open it as in §3.3; macOS checks every new download again.
   - Windows: delete the old folder and extract the new one to the same place, under the same folder name, so that starting at sign-in still finds `Mindweave.exe`. If Mindweave is still running, Windows cannot delete the folder: quit it first (step 1). Then start it as in §4.3. If the new folder has another name or place, **Settings › Quoting** shows starting at sign-in as off; turn it on again there.
4. **Start Mindweave.** Your data stays where it was (§7).

**When the data format changes.** Some versions upgrade the data the first time they start. Mindweave first makes a backup in the `backups` folder of its data folder, keeping at most 5 such copies, and tells you when the upgrade has finished. If an upgrade fails, Mindweave shows a recovery page. It never replaces your data with a backup by itself.

**Going back to an older version.** An older Mindweave does not write to data from a newer one; it says the data is from a newer version of Mindweave. Either open it with the newer version again, or restore an earlier backup from that page. The newer data is not deleted: it stays in the data folder, and the newer version can restore it from **Settings › Data and workspaces › Data and storage** (设置 › 数据与工作区 › 数据与存储).

**After an update on macOS:**

- Every release is signed with the same certificate, so macOS should keep the permissions in §3.5. If **Settings › Quoting** still shows a permission as **Not allowed** (未允许) while the list in System Settings shows Mindweave switched on, remove Mindweave from that list with **−**, and allow it again.
- macOS may ask for your login password before the new version can read the keys Mindweave saved. This is the keychain asking whether this copy may read them. Each saved key asks on its own: each model connection's key, the web search key, and each MCP server's secrets. Choose **Always Allow** each time. Answer within 30 seconds. Otherwise Mindweave stops waiting and says "The system's key store did not answer within 30 seconds; unlock it and retry." Then answer the keychain's question and try again.

**The runtime inside.** Mindweave carries its own .NET runtime. macOS and Windows updates do not update it; it is updated with each new version of Mindweave.

## 7. Where your data lives

Mindweave keeps your data in one folder per user. Your keys and starting at login are kept by the system (see below).

| System | Data folder |
| --- | --- |
| macOS | `~/Library/Application Support/Mindweave/release/` |
| Windows | `%LOCALAPPDATA%\Mindweave\release\` |

**Settings › Data and workspaces › Data and storage** (设置 › 数据与工作区 › 数据与存储) shows the folder as **Data folder** (数据目录), with an **Open data location** (打开数据位置) button beside it.

What is in it:

| Item | What it is |
| --- | --- |
| `mindweave.db` | Your workspaces, conversations, summaries and settings |
| `resources/` | The originals of your attachments |
| `backups/` | Backups Mindweave makes before a data upgrade (it keeps at most 5 of these), before a deletion or a restore, and when you erase deleted content for good. Backups of the other kinds stay until you delete them. |
| `mcp/` | The working folders of the MCP servers you added |
| `logs/` | One file per day, the last 14 days: errors and timings, never conversation text or keys |
| `zoom`, `text-size`, the language file | The zoom, text size and interface language of this computer |
| `instance.lock` | Makes sure only one Mindweave opens this data |

**API keys are not in this folder.** They are in the system's key store, under names that start with `Mindweave.release`.

**The release build keeps its own data.** The downloaded Mindweave always uses the folder named `release`. If you also build Mindweave from source, a default (Debug) build uses a `dev` folder beside it, with its own keys and its own single window, so the two never open each other's data. A build you make with `dotnet publish`, or run with `-c Release`, uses `release` too. It shares the downloaded app's data, keys and single window. If it is built from newer source, it may upgrade that data; the downloaded Mindweave then refuses it as data from a newer version. So for your own builds, use the default Debug build. Or point a Release build at another folder with the `MINDWEAVE_DATA_DIR` environment variable; that keeps the data and the window apart, but the keys stay shared.

**Copies outside Mindweave.** Time Machine, File History and synced folders may hold copies of this folder. Mindweave does not reach them.

## 8. Uninstalling and removing data

### 8.1 Keep your content first

If you may want your content later, click the workspace switcher at the top of the sidebar and choose **Back up to a file…** (备份到文件…). Keep the file somewhere safe. It holds the ticked workspaces with their attachments. It does not hold keys or connection settings. **Import…** (导入…) in the same list brings it back, on this or another computer.

### 8.2 Remove from inside Mindweave

These are in **Settings › Data and workspaces › Data and storage** (设置 › 数据与工作区 › 数据与存储), in the card **Erase data and keys** (清除数据与密钥):

- **Remove all keys…** (移除所有密钥…) removes every key Mindweave saved in the key store. Your data stays.
- **Erase all data…** (清除全部数据…) removes all workspaces, backups, the log and every key, and returns Mindweave to its first start. You confirm by typing the action's name. It cannot be undone.

If you use starting at login, turn it off in **Settings › Quoting** (设置 › 引用) before you remove the app.

### 8.3 Remove the app

- **macOS:** quit Mindweave, then drag `Mindweave.app` from Applications to the Trash.
- **Windows:** quit Mindweave with **Quit** (退出) from its item in the taskbar's notification area, then delete its folder. Closing the window is not enough: Mindweave keeps running, and Windows cannot delete the folder while it does.

### 8.4 Remove what is left

Removing the app does not remove your data or your keys. To remove everything:

1. **The data folder.** Delete the folder from §7. **Erase all data** leaves the zoom, text-size and language files and `instance.lock` there, so delete the folder too. If the `Mindweave` folder above it is then empty, delete it as well. Once the app is removed, its **Open data location** button is gone, so find the folder yourself:
   - macOS: the `Library` folder is hidden. In Finder, choose **Go › Go to Folder…** and type `~/Library/Application Support/Mindweave`.
   - Windows: type `%LOCALAPPDATA%\Mindweave` into File Explorer's address bar.
2. **The keys,** if you did not remove them in §8.2:
   - macOS: open **Keychain Access** (find it with Spotlight: press ⌘ Space and type its name), search for `Mindweave.release`, and delete the items found.
   - Windows: open **Control Panel › Credential Manager › Windows Credentials**. Under **Generic Credentials**, remove the entries that start with `Mindweave.release/`.
3. **Starting at login,** if you did not turn it off:
   - macOS: **System Settings › General › Login Items**.
   - Windows: only Mindweave removes its entry, when you turn starting at sign-in off in **Settings › Quoting**. **Settings › Apps › Startup** in Windows can only switch the entry "Mindweave" off; it stays there. If you already deleted the folder: put it back, start Mindweave, turn the setting off, quit Mindweave, then delete the folder again.
4. **macOS permissions:** in **System Settings › Privacy & Security**, remove Mindweave with **−** from both lists in §3.5: **Accessibility** (on newer macOS, **Device Control and Data Access**) and **Screen & System Audio Recording**.

