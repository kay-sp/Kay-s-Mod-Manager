using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KaysModManager
{
    public partial class Form1 : Form
    {
        private static readonly HttpClient http = new HttpClient();

        private const string CatalogUrl =
            "https://raw.githubusercontent.com/kay-sp/gmod-mods/main/mods.json";

        private const string DownloadBase =
            "https://raw.githubusercontent.com/kay-sp/gmod-mods/main/";

        private TextBox gamePath = new TextBox();
        private Label statusLabel = new Label();
        private ListView modList = new ListView();
        private TextBox modDescription = new TextBox();

        private Button refreshButton = new Button();
        private Button installButton = new Button();
        private Button uninstallButton = new Button();
        private Button infoButton = new Button();
        private Button disableButton = new Button();

        private ModInfo? selectedMod;
        private List<ModInfo> catalogMods = new List<ModInfo>();

        private readonly string trackingFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KaysModManager",
            "installed.json");

        private Dictionary<string, string> installedMods =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Form1()
        {
            InitializeComponent();
            LoadTracking();
            BuildInterface();

            Shown += async (s, e) => await RefreshCatalogAsync();
        }

        private void BuildInterface()
        {
            Text = "Kay's Mod Manager";
            ClientSize = new Size(720, 440);
            MinimumSize = new Size(620, 390);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(240, 240, 240);
            Font = new Font("Segoe UI", 9);

            TabControl tabs = new TabControl { Dock = DockStyle.Fill };

            TabPage plugins = new TabPage("Plugins");
            TabPage utilities = new TabPage("Utilities");
            TabPage browser = new TabPage("Mod Browser");

            tabs.TabPages.Add(plugins);
            tabs.TabPages.Add(utilities);
            tabs.TabPages.Add(browser);

            Panel topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = BackColor
            };

            Label pathLabel = new Label
            {
                Text = "Garry's Mod Folder Path:",
                Location = new Point(12, 5),
                AutoSize = true
            };

            gamePath.SetBounds(12, 25, 640, 23);
            gamePath.Text =
                @"C:\Program Files (x86)\Steam\steamapps\common\GarrysMod";
            gamePath.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Button browse = new Button
            {
                Text = "...",
                Width = 40,
                Height = 25,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            browse.Click += BrowseFolder;

            topPanel.Controls.Add(pathLabel);
            topPanel.Controls.Add(gamePath);
            topPanel.Controls.Add(browse);

            topPanel.Resize += (s, e) =>
            {
                gamePath.Width = topPanel.ClientSize.Width - 80;
                browse.Location = new Point(topPanel.ClientSize.Width - 52, 24);
            };

            AddActionButton(
                plugins, "Uninstall All Mods", 12, 20,
                async () => await UninstallAllModsAsync());

            AddActionButton(
                plugins, "Backup Mods Folder", 12, 60,
                BackupModsFolder);

            Label foldersTitle = new Label
            {
                Text = "Important Folders",
                AutoSize = true,
                Location = new Point(485, 15),
                Font = new Font("Segoe UI", 9, FontStyle.Bold)
            };
            plugins.Controls.Add(foldersTitle);

            AddActionButton(plugins, "Game Folder", 485, 45, OpenGameFolder, 160);
            AddActionButton(plugins, "Config Folder", 485, 85, OpenConfigFolder, 160);

            AddActionButton(utilities, "Open Game Folder", 12, 20, OpenGameFolder);
            AddActionButton(utilities, "Open Config Folder", 12, 60, OpenConfigFolder);
            AddActionButton(
                utilities, "Check for Updates", 12, 100,
                async () => await CheckForUpdatesAsync());

            BuildModBrowser(browser);

            Panel bottomPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 46,
                BackColor = BackColor
            };

            statusLabel.Text = "Status: Ready.";
            statusLabel.SetBounds(12, 10, 220, 25);
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            bottomPanel.Controls.Add(statusLabel);

            FlowLayoutPanel actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 475,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 5, 5, 0)
            };

            installButton = new Button
            {
                Text = "Install",
                Size = new Size(105, 28),
                Enabled = false
            };
            installButton.Click += async (s, e) => await InstallSelectedModAsync();

            infoButton = new Button
            {
                Text = "View Mod Info",
                Size = new Size(105, 28),
                Enabled = false
            };
            infoButton.Click += ShowModInfo;

            disableButton = new Button
            {
                Text = "Disable Mods",
                Size = new Size(105, 28)
            };
            disableButton.Click += async (s, e) => await ToggleModsAsync();

            uninstallButton = new Button
            {
                Text = "Uninstall Mod",
                Size = new Size(105, 28),
                Enabled = false
            };
            uninstallButton.Click += async (s, e) => await UninstallSelectedModAsync();

            actions.Controls.Add(installButton);
            actions.Controls.Add(infoButton);
            actions.Controls.Add(disableButton);
            actions.Controls.Add(uninstallButton);

            bottomPanel.Controls.Add(actions);

            Controls.Add(tabs);
            Controls.Add(bottomPanel);
            Controls.Add(topPanel);
        }

        private void BuildModBrowser(TabPage browser)
        {
            Label heading = new Label
            {
                Text = "Available Garry's Mod Addons",
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                Location = new Point(12, 12),
                AutoSize = true
            };

            refreshButton = new Button
            {
                Text = "Refresh",
                Size = new Size(90, 28),
                Location = new Point(590, 10),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            refreshButton.Click += async (s, e) => await RefreshCatalogAsync();

            modList = new ListView
            {
                Location = new Point(12, 48),
                Size = new Size(660, 190),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = false
            };

            modList.Columns.Add("Mod Name", 300);
            modList.Columns.Add("Version", 100);
            modList.Columns.Add("Installation", 220);

            modList.SelectedIndexChanged += (s, e) =>
            {
                selectedMod = modList.SelectedItems.Count > 0
                    ? modList.SelectedItems[0].Tag as ModInfo
                    : null;

                UpdateSelectionButtons();
                modDescription.Text = selectedMod?.Description ?? "";
            };

            Label descriptionLabel = new Label
            {
                Text = "Description:",
                Location = new Point(12, 250),
                AutoSize = true
            };

            modDescription = new TextBox
            {
                Location = new Point(12, 273),
                Size = new Size(660, 65),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical
            };

            browser.Controls.Add(heading);
            browser.Controls.Add(refreshButton);
            browser.Controls.Add(modList);
            browser.Controls.Add(descriptionLabel);
            browser.Controls.Add(modDescription);
        }

        private void UpdateSelectionButtons()
        {
            bool exists = selectedMod != null && IsInstalled(selectedMod);

            installButton.Enabled = selectedMod != null;
            installButton.Text = exists ? "Update" : "Install";
            uninstallButton.Enabled = exists;
            infoButton.Enabled = selectedMod != null;
        }

        private async Task RefreshCatalogAsync()
        {
            string? previouslySelectedId = selectedMod?.Id;

            refreshButton.Enabled = false;
            SetStatus("Loading mod catalog...");

            try
            {
                string json = await http.GetStringAsync(CatalogUrl);

                ModCatalog? result =
                    JsonSerializer.Deserialize<ModCatalog>(
                        json,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                if (result?.Mods == null)
                    throw new Exception("The catalog has no mods list.");

                catalogMods = result.Mods.Where(IsValidMod).ToList();
                modList.Items.Clear();

                foreach (ModInfo mod in catalogMods)
                {
                    string status = IsDisabled(mod)
                        ? "Disabled"
                        : IsInstalled(mod)
                            ? "Installed"
                            : "Not installed";

                    ListViewItem item = new ListViewItem(mod.Name);
                    item.SubItems.Add(mod.Version);
                    item.SubItems.Add(status);
                    item.Tag = mod;
                    modList.Items.Add(item);
                }

                if (!string.IsNullOrWhiteSpace(previouslySelectedId))
                    SelectModById(previouslySelectedId);

                UpdateSelectionButtons();
                SetStatus($"Loaded {catalogMods.Count} mods.");
            }
            catch (Exception ex)
            {
                SetStatus("Could not load mod catalog.");
                MessageBox.Show(
                    "KMM couldn't load mods.json.\n\n" + ex.Message,
                    "Catalog Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                refreshButton.Enabled = true;
            }
        }

        private async Task CheckForUpdatesAsync()
        {
            await RefreshCatalogAsync();

            var updates = catalogMods
                .Where(m =>
                    installedMods.ContainsKey(m.Id) &&
                    installedMods[m.Id] != m.Version)
                .Select(m => m.Name)
                .ToList();

            if (updates.Count == 0)
            {
                MessageBox.Show(
                    "No updates were found for KMM-managed mods.",
                    "Update Check",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(
                    "Updates are available for:\n\n" +
                    string.Join("\n", updates) +
                    "\n\nSelect a mod in the Mod Browser and press Update.",
                    "Updates Available",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private async Task InstallSelectedModAsync()
        {
            if (selectedMod == null)
                return;

            ModInfo mod = selectedMod;

            if (!IsValidMod(mod))
            {
                MessageBox.Show("This mod has invalid catalog information.");
                return;
            }

            string addons = GetAddonsFolder();
            string disabledFolder = GetDisabledFolder();
            string destination = Path.Combine(addons, mod.Id);
            string disabledDestination = Path.Combine(disabledFolder, mod.Id);

            string? zipPath = null;
            string? staging = null;
            string? prepared = null;
            string? oldLocation = null;

            SetBusy(true);

            try
            {
                Directory.CreateDirectory(addons);

                string downloadUrl = DownloadBase + Uri.EscapeDataString(mod.File);
                SetStatus("Downloading " + mod.Name + "...");

                byte[] data = await http.GetByteArrayAsync(downloadUrl);

                zipPath = Path.Combine(
                    Path.GetTempPath(),
                    Guid.NewGuid().ToString("N") + ".zip");

                await File.WriteAllBytesAsync(zipPath, data);

                staging = Path.Combine(
                    Path.GetTempPath(),
                    "KMM_Extract_" + Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(staging);
                SetStatus("Extracting " + mod.Name + "...");

                ZipFile.ExtractToDirectory(zipPath, staging);

                // Find the actual addon root inside any ZIP wrapper folders.
                string addonRoot = FindAddonRoot(staging);

                prepared = Path.Combine(
                    Path.GetTempPath(),
                    "KMM_Ready_" + Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(prepared);

                // Copy the complete addon folder contents, preserving subfolders.
                CopyDirectoryContents(addonRoot, prepared);

                if (!Directory.EnumerateFileSystemEntries(prepared).Any())
                    throw new Exception("The addon folder was empty.");

                // Keep the old copy temporarily so a failed update can be rolled back.
                if (Directory.Exists(destination))
                {
                    oldLocation = destination + ".kmm-old-" +
                        Guid.NewGuid().ToString("N");
                    Directory.Move(destination, oldLocation);
                }
                else if (Directory.Exists(disabledDestination))
                {
                    oldLocation = disabledDestination + ".kmm-old-" +
                        Guid.NewGuid().ToString("N");
                    Directory.Move(disabledDestination, oldLocation);
                }

                try
                {
                    Directory.Move(prepared, destination);
                    prepared = null;
                }
                catch
                {
                    if (oldLocation != null && Directory.Exists(oldLocation))
                    {
                        Directory.Move(oldLocation, destination);
                        oldLocation = null;
                    }

                    throw;
                }

                installedMods[mod.Id] = mod.Version;
                SaveTracking();

                if (oldLocation != null && Directory.Exists(oldLocation))
                    Directory.Delete(oldLocation, true);

                SetStatus(mod.Name + " installed.");
                MessageBox.Show(
                    mod.Name + " was installed successfully!",
                    "Installation Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                await RefreshCatalogAsync();
                SelectModById(mod.Id);
            }
            catch (Exception ex)
            {
                SetStatus("Installation failed.");
                MessageBox.Show(
                    "KMM couldn't install this mod.\n\n" + ex.Message,
                    "Installation Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
                TryDeleteFile(zipPath);
                TryDeleteDirectory(staging);
                TryDeleteDirectory(prepared);
            }
        }

        private string FindAddonRoot(string extractionFolder)
        {
            string[] markers =
            {
                "lua", "materials", "models", "sound",
                "resource", "scripts", "gamemodes",
                "addon.json", "addon.txt", "info.txt"
            };

            var directories = new List<string> { extractionFolder };
            directories.AddRange(
                Directory.GetDirectories(
                    extractionFolder,
                    "*",
                    SearchOption.AllDirectories));

            var candidates = directories
                .Where(directory => markers.Any(marker =>
                    Directory.Exists(Path.Combine(directory, marker)) ||
                    File.Exists(Path.Combine(directory, marker))))
                .OrderByDescending(directory => markers.Count(marker =>
                    Directory.Exists(Path.Combine(directory, marker)) ||
                    File.Exists(Path.Combine(directory, marker))))
                .ThenBy(directory => directory.Length)
                .ToList();

            if (candidates.Count == 0)
            {
                throw new Exception(
                    "Couldn't find the actual Garry's Mod addon folder. " +
                    "The ZIP may have an unexpected structure.");
            }

            return candidates[0];
        }

        private void CopyDirectoryContents(string source, string destination)
        {
            // Create each destination folder before copying files into it.
            Directory.CreateDirectory(destination);

            foreach (string file in Directory.GetFiles(source))
            {
                string target = Path.Combine(destination, Path.GetFileName(file));
                File.Copy(file, target, true);
            }

            foreach (string directory in Directory.GetDirectories(source))
            {
                string target = Path.Combine(
                    destination,
                    Path.GetFileName(directory));

                CopyDirectoryContents(directory, target);
            }
        }

        private async Task UninstallSelectedModAsync()
        {
            if (selectedMod == null)
                return;

            ModInfo mod = selectedMod;
            string active = Path.Combine(GetAddonsFolder(), mod.Id);
            string disabled = Path.Combine(GetDisabledFolder(), mod.Id);

            bool folderExists =
                Directory.Exists(active) || Directory.Exists(disabled);

            if (!folderExists)
            {
                MessageBox.Show("The mod folder could not be found.");
                return;
            }

            bool tracked = installedMods.ContainsKey(mod.Id);

            string message = tracked
                ? "Are you sure you want to uninstall " + mod.Name + "?"
                : "KMM found this mod folder, but it wasn't recorded as installed.\n\n" +
                  "KMM can still remove it if you confirm.\n\n" +
                  "Folder:\n" + (Directory.Exists(active) ? active : disabled);

            DialogResult answer = MessageBox.Show(
                message,
                "Confirm Uninstall",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (answer != DialogResult.Yes)
                return;

            try
            {
                if (Directory.Exists(active))
                    Directory.Delete(active, true);

                if (Directory.Exists(disabled))
                    Directory.Delete(disabled, true);

                installedMods.Remove(mod.Id);
                SaveTracking();

                SetStatus(mod.Name + " uninstalled.");
                await RefreshCatalogAsync();
                SelectModById(mod.Id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Couldn't uninstall the mod.\n\n" + ex.Message,
                    "Uninstall Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task UninstallAllModsAsync()
        {
            if (installedMods.Count == 0)
            {
                MessageBox.Show("KMM has no tracked mods to uninstall.");
                return;
            }

            DialogResult answer = MessageBox.Show(
                "This will uninstall all mods managed by KMM.\n\n" +
                "Other addons will be left alone.\n\nContinue?",
                "Uninstall All KMM Mods",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (answer != DialogResult.Yes)
                return;

            try
            {
                foreach (string id in installedMods.Keys.ToList())
                {
                    string active = Path.Combine(GetAddonsFolder(), id);
                    string disabled = Path.Combine(GetDisabledFolder(), id);

                    if (Directory.Exists(active))
                        Directory.Delete(active, true);

                    if (Directory.Exists(disabled))
                        Directory.Delete(disabled, true);
                }

                installedMods.Clear();
                SaveTracking();

                await RefreshCatalogAsync();
                SetStatus("All KMM-managed mods uninstalled.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Couldn't uninstall all mods.\n\n" + ex.Message,
                    "Uninstall Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task ToggleModsAsync()
        {
            if (installedMods.Count == 0)
            {
                MessageBox.Show("There are no KMM-managed mods to disable.");
                return;
            }

            string addons = GetAddonsFolder();
            string disabledFolder = GetDisabledFolder();

            try
            {
                Directory.CreateDirectory(addons);
                Directory.CreateDirectory(disabledFolder);

                bool anyActive = installedMods.Keys.Any(id =>
                    Directory.Exists(Path.Combine(addons, id)));

                foreach (string id in installedMods.Keys)
                {
                    string active = Path.Combine(addons, id);
                    string disabled = Path.Combine(disabledFolder, id);

                    if (anyActive)
                    {
                        if (Directory.Exists(active) && !Directory.Exists(disabled))
                            Directory.Move(active, disabled);
                    }
                    else
                    {
                        if (Directory.Exists(disabled) && !Directory.Exists(active))
                            Directory.Move(disabled, active);
                    }
                }

                SetStatus(anyActive ? "KMM mods disabled." : "KMM mods enabled.");
                await RefreshCatalogAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Couldn't change mod status.\n\n" + ex.Message,
                    "Mod Status Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void BackupModsFolder()
        {
            string addons = GetAddonsFolder();

            if (!Directory.Exists(addons))
            {
                MessageBox.Show("The addons folder doesn't exist yet.");
                return;
            }

            try
            {
                string backupRoot = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "KMM Backups");

                Directory.CreateDirectory(backupRoot);

                string backup = Path.Combine(
                    backupRoot,
                    "addons-" + DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss"));

                CopyDirectoryContents(addons, backup);

                SetStatus("Backup created.");
                MessageBox.Show(
                    "Your addons folder was backed up to:\n\n" + backup,
                    "Backup Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Backup failed.\n\n" + ex.Message,
                    "Backup Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void OpenGameFolder()
        {
            OpenFolder(gamePath.Text);
        }

        private void OpenConfigFolder()
        {
            OpenFolder(Path.Combine(gamePath.Text, "garrysmod", "cfg"));
        }

        private void OpenFolder(string path)
        {
            if (!Directory.Exists(path))
            {
                MessageBox.Show(
                    "Folder not found:\n\n" + path,
                    "Folder Not Found",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }

        private void LoadTracking()
        {
            try
            {
                if (File.Exists(trackingFile))
                {
                    string json = File.ReadAllText(trackingFile);
                    installedMods =
                        JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                        ?? new Dictionary<string, string>(
                            StringComparer.OrdinalIgnoreCase);
                }
            }
            catch
            {
                installedMods = new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
            }
        }

        private void SaveTracking()
        {
            string? directory = Path.GetDirectoryName(trackingFile);

            if (directory == null)
                throw new Exception("Couldn't determine the KMM tracking folder.");

            Directory.CreateDirectory(directory);

            File.WriteAllText(
                trackingFile,
                JsonSerializer.Serialize(
                    installedMods,
                    new JsonSerializerOptions { WriteIndented = true }));
        }

        private bool IsInstalled(ModInfo mod)
        {
            return Directory.Exists(Path.Combine(GetAddonsFolder(), mod.Id))
                || IsDisabled(mod);
        }

        private bool IsDisabled(ModInfo mod)
        {
            return Directory.Exists(
                Path.Combine(GetDisabledFolder(), mod.Id));
        }

        private string GetAddonsFolder()
        {
            return Path.Combine(gamePath.Text, "garrysmod", "addons");
        }

        private string GetDisabledFolder()
        {
            return Path.Combine(gamePath.Text, "garrysmod", "addons_disabled");
        }

        private bool IsValidMod(ModInfo mod)
        {
            if (string.IsNullOrWhiteSpace(mod.Id) ||
                string.IsNullOrWhiteSpace(mod.Name) ||
                string.IsNullOrWhiteSpace(mod.File))
                return false;

            bool validId = mod.Id.All(c =>
                char.IsLetterOrDigit(c) || c == '-' || c == '_');

            bool validFile =
                Path.GetFileName(mod.File) == mod.File &&
                mod.File.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

            return validId && validFile;
        }

        private void AddActionButton(
            Control parent,
            string text,
            int x,
            int y,
            Action action,
            int width = 225)
        {
            Button button = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, 32)
            };

            button.Click += (s, e) => action();
            parent.Controls.Add(button);
        }

        private void BrowseFolder(object? sender, EventArgs e)
        {
            using FolderBrowserDialog dialog = new FolderBrowserDialog();

            if (Directory.Exists(gamePath.Text))
                dialog.SelectedPath = gamePath.Text;

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                gamePath.Text = dialog.SelectedPath;
                SetStatus("Game folder selected.");
            }
        }

        private void ShowModInfo(object? sender, EventArgs e)
        {
            if (selectedMod == null)
                return;

            MessageBox.Show(
                selectedMod.Name + "\nVersion: " + selectedMod.Version +
                "\n\n" + selectedMod.Description,
                "Mod Information",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void SelectModById(string id)
        {
            foreach (ListViewItem item in modList.Items)
            {
                if (item.Tag is ModInfo mod &&
                    mod.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                {
                    item.Selected = true;
                    item.Focused = true;
                    item.EnsureVisible();
                    break;
                }
            }
        }

        private void SetBusy(bool busy)
        {
            refreshButton.Enabled = !busy;
            disableButton.Enabled = !busy;

            installButton.Enabled = !busy && selectedMod != null;
            uninstallButton.Enabled =
                !busy && selectedMod != null && IsInstalled(selectedMod);
            infoButton.Enabled = !busy && selectedMod != null;
        }

        private void SetStatus(string message)
        {
            statusLabel.Text = "Status: " + message;
        }

        private void TryDeleteFile(string? path)
        {
            try
            {
                if (path != null && File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        private void TryDeleteDirectory(string? path)
        {
            try
            {
                if (path != null && Directory.Exists(path))
                    Directory.Delete(path, true);
            }
            catch { }
        }

        private class ModCatalog
        {
            [JsonPropertyName("mods")]
            public ModInfo[]? Mods { get; set; }
        }

        private class ModInfo
        {
            [JsonPropertyName("id")]
            public string Id { get; set; } = "";

            [JsonPropertyName("name")]
            public string Name { get; set; } = "";

            [JsonPropertyName("version")]
            public string Version { get; set; } = "";

            [JsonPropertyName("file")]
            public string File { get; set; } = "";

            [JsonPropertyName("description")]
            public string Description { get; set; } = "";
        }
    }
}
