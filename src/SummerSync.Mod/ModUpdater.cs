using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using SummerSync.Core;
using SummerSync.Core.Logging;
using SummerSync.Unity.Net;
using SummerSync.Core.Ui;
using SummerSync.Unity.Ui;
using UnityEngine;

namespace SummerSync.Unity
{
    /// <summary>
    /// The main menu's offer to update the mod, done by the mod itself: no program is started (MSCLoader stops any mod
    /// that starts cmd, PowerShell or a script, and says so as malicious), and the game's Mono and Unity's own downloads
    /// cannot speak to GitHub or the site (TLS 1.0 only): the Steam client fetches for it (<see cref="SteamDownload"/>).
    /// The first time the menu shows, the latest release's version.txt is fetched from the site (its tag and the SHA-256
    /// of its SummerSync.dll, tools/Publish.ps1; <see cref="Edition.VersionFile"/>). If the tag is not this build's
    /// (<see cref="UpdateCheck"/>), the menu offers it. Accepted, the release's SummerSync.dll is fetched from GitHub
    /// (the repository in github-repo.txt) and checked against that SHA-256; the mod in the Mods folder is kept as
    /// SummerSync.dll.prev and the new one put in its place (Windows lets a loaded file be renamed). It is used the next
    /// time the game starts: the menu says so and offers to close the game. Never during a session.
    ///
    /// That is the developers' edition. The public one only says that there is a newer build and where to get it (the
    /// site's download page, opened in the browser): it installs nothing.
    /// </summary>
    internal static class ModUpdater
    {
        private const string RepoResource = "SummerSync.updater.github-repo.txt";
        private const string ModFile = "SummerSync.dll";
        private const float Width = 440f;
        private const double MostWaiting = 120.0;

        private static Stage stage = Stage.NotAsked;
        private static SteamDownload asking;
        private static double askedAt;
        private static string latest;
        private static string expectedHash;
        private static string problem;
        private static bool confirming;
        private static readonly UiText versionText = new UiText();
        private static readonly UiText progressText = new UiText();
        private static readonly UiText problemText = new UiText();
        private static string versionFor;
        private static int progressShown = -1;

        private enum Stage
        {
            NotAsked,
            Asking,
            UpToDate,
            Offered,
            Downloading,
            Installed,
            Failed,
            Off,
        }

        /// <summary>Once per frame; it starts asking the first time the main menu shows.</summary>
        public static void Update(double now, bool inMenu)
        {
            if (stage == Stage.NotAsked)
            {
                if (inMenu)
                {
                    askedAt = now;
                    Ask();
                }

                return;
            }

            if (asking == null || (stage != Stage.Asking && stage != Stage.Downloading))
            {
                return;
            }

            asking.Update();
            if (!asking.Done && now - askedAt > MostWaiting)
            {
                asking.Dispose();
                asking = null;
                if (stage == Stage.Asking)
                {
                    stage = Stage.Off;
                    ModRuntime.Log.Info(LogCategory.General, "Update: Steam did not answer about the latest build in " + MostWaiting + " s; the main menu offers no update.");
                }
                else
                {
                    Fail(Texts.Pick("Steam did not finish downloading it.", "Steam no terminó de bajarlo."));
                }

                return;
            }

            if (asking.Done)
            {
                if (stage == Stage.Asking)
                {
                    Heard();
                }
                else
                {
                    Install();
                }
            }
        }

        /// <summary>The offer, in a corner of the main menu, while there is no session.</summary>
        public static void OnGUI(bool inMenu, bool inSession)
        {
            bool shown = stage == Stage.Offered || stage == Stage.Downloading || stage == Stage.Installed || stage == Stage.Failed;
            if (!inMenu || inSession || !shown)
            {
                return;
            }

            // A window of the game's look at the top right, under MSCLoader's corner: the menu's column fills the bottom right
            // down to the edge (with another mod's button in it, past where the old offer was). Drawn with the UI kit begun.
            float width = Mathf.Min(Screen.width - Ui.Ui.U(32f), Ui.Ui.U(Width + 40f));
            float pad = Ui.Ui.U(12f);
            float line = Ui.Ui.RowOf(UiRole.Body);
            float control = Ui.Ui.RowOf(UiRole.Button);
            int smallPx = Ui.Ui.Px(UiRole.Small);
            float inner = width - (2f * pad);
            float height = pad + Ui.Ui.RowOf(UiRole.Title) + pad + line + (2f * Ui.Ui.RowOf(UiRole.Small)) + pad + control + pad;
            var window = new Rect(Screen.width - width - Ui.Ui.U(16f), Ui.Ui.U(150f), width, height);
            if (!ReferenceEquals(versionFor, latest))
            {
                versionFor = latest;
                versionText.Set("SummerSync " + (latest ?? string.Empty));
            }

            Rect body = Ui.Ui.Window(window, Ui.Ui.Of(Texts.Pick("New version", "Versión nueva")));
            var first = new Rect(body.x, body.y, inner, line);
            var second = new Rect(body.x, first.yMax, inner, body.yMax - control - pad - first.yMax);
            var button = new Rect(body.x, body.yMax - control, inner, control);
            float half = Mathf.Floor((inner - Ui.Ui.U(8f)) * 0.5f);
            var left = new Rect(body.x, button.y, half, control);
            var right = new Rect(body.xMax - half, button.y, half, control);
            switch (stage)
            {
                case Stage.Offered:
                    Ui.Ui.Body(first, versionText, UiColors.Yellow);
                    if (!Edition.Developer)
                    {
                        Ui.Ui.Paragraph(second, Ui.Ui.Of(Texts.Pick("Get it at " + Edition.Site + ".", "Bajala de " + Edition.Site + ".")), UiFace.Body, smallPx, UiColors.Muted, TextAnchor.MiddleLeft);
                        if (Ui.Ui.Button(left, Texts.Pick("Open the page", "Abrir la página"), true, UiButton.Main))
                        {
                            Application.OpenURL(Edition.DownloadPage);
                        }

                        if (Ui.Ui.Button(right, Texts.Pick("Not now", "Ahora no")))
                        {
                            stage = Stage.Off;
                        }
                    }
                    else if (!confirming)
                    {
                        Ui.Ui.Paragraph(second, Ui.Ui.Of(Texts.Pick("You have ", "Tenés ") + UpdateCheck.TagOf(BuildInfo.InformationalVersion) + "."), UiFace.Body, smallPx, UiColors.Muted, TextAnchor.MiddleLeft);
                        if (Ui.Ui.Button(button, Texts.Pick("Update", "Actualizar"), true, UiButton.Main))
                        {
                            confirming = true;
                        }
                    }
                    else
                    {
                        Ui.Ui.Paragraph(second, Ui.Ui.Of(Texts.Pick("It is downloaded and installed; used the next time you open the game.", "Se baja e instala; se usa la próxima vez que abras el juego.")), UiFace.Body, smallPx, UiColors.Muted, TextAnchor.MiddleLeft);
                        if (Ui.Ui.Button(left, Texts.Pick("Yes, update", "Sí, actualizar"), true, UiButton.Main))
                        {
                            Download();
                        }

                        if (Ui.Ui.Button(right, Texts.Pick("Not now", "Ahora no")))
                        {
                            confirming = false;
                        }
                    }

                    break;
                case Stage.Downloading:
                    Ui.Ui.Body(first, versionText, UiColors.Yellow);
                    int percent = asking != null ? Mathf.RoundToInt(asking.Progress * 100f) : -1;
                    if (percent != progressShown)
                    {
                        progressShown = percent;
                        progressText.Set(percent >= 0 ? percent + " %" : string.Empty);
                    }

                    Ui.Ui.Label(second, progressText, UiFace.Caps, UiRole.Heading, UiColors.White, TextAnchor.MiddleLeft, true);
                    break;
                case Stage.Installed:
                    Ui.Ui.Body(first, versionText, UiColors.Good);
                    Ui.Ui.Paragraph(second, Ui.Ui.Of(Texts.Pick("Installed. Close the game and open it again to use it.", "Instalada. Cerrá el juego y volvé a abrirlo para usarla.")), UiFace.Body, smallPx, UiColors.Muted, TextAnchor.MiddleLeft);
                    if (Ui.Ui.Button(button, Texts.Pick("Close the game", "Cerrar el juego"), true, UiButton.Main))
                    {
                        Application.Quit();
                    }

                    break;
                case Stage.Failed:
                    Ui.Ui.Body(first, Ui.Ui.Of(Texts.Pick("The update failed.", "No se pudo actualizar.")), UiColors.Bad);
                    problemText.Set(problem + Texts.Pick(" Try actualizar.cmd.", " Probá con actualizar.cmd."));
                    Ui.Ui.Paragraph(second, problemText, UiFace.Body, smallPx, UiColors.Warning, TextAnchor.MiddleLeft);
                    if (Ui.Ui.Button(button, Texts.Pick("Close this notice", "Cerrar este aviso")))
                    {
                        stage = Stage.Off;
                    }

                    break;
            }
        }

        /// <summary>For the console ("ss update"): where the update stands; "install" installs what is offered.</summary>
        public static string Report(string what)
        {
            if (string.Equals(what, "install", StringComparison.OrdinalIgnoreCase))
            {
                if (!Edition.Developer)
                {
                    return "This build does not install updates: get the new one at " + Edition.Site + ".";
                }

                if (stage != Stage.Offered)
                {
                    return "Nothing to install: " + stage + ".";
                }

                Download();
                return "Downloading " + latest + ".";
            }

            return "Update: " + stage + "; this build is " + UpdateCheck.TagOf(BuildInfo.InformationalVersion) + (latest != null ? ", the latest published " + latest : string.Empty)
                + (problem != null ? "; " + problem : string.Empty) + (stage == Stage.Downloading && asking != null ? "; " + Mathf.RoundToInt(asking.Progress * 100f) + " % here" : string.Empty) + ".";
        }

        private static void Ask()
        {
            try
            {
                asking = Fetch(Edition.VersionFile);
                stage = Stage.Asking;
                ModRuntime.Log.Info(LogCategory.General, "Update: asking " + Edition.VersionFile + " which build is the latest published one (this is " + UpdateCheck.TagOf(BuildInfo.InformationalVersion) + ").");
            }
            catch (Exception exception)
            {
                stage = Stage.Off;
                ModRuntime.Log.Warning(LogCategory.General, "Update: could not ask which build is the latest (" + exception.Message + "); the main menu offers no update.");
            }
        }

        private static void Heard()
        {
            SteamDownload done = asking;
            asking = null;
            done.Dispose();
            string tag;
            string hash;
            if (done.Error != null || !UpdateCheck.ReadVersion(Encoding.UTF8.GetString(done.Bytes), out tag, out hash))
            {
                stage = Stage.Off;
                ModRuntime.Log.Info(LogCategory.General, "Update: the latest build could not be read (" + (done.Error ?? "not a version.txt") + "); the main menu offers no update.");
                return;
            }

            latest = tag;
            expectedHash = hash;
            stage = UpdateCheck.Differs(tag, BuildInfo.InformationalVersion) ? Stage.Offered : Stage.UpToDate;
            ModRuntime.Log.Info(LogCategory.General, "Update: the latest published build is " + tag + (stage == Stage.Offered ? "; this one is another, so the main menu offers it." : ", this one."));
        }

        private static void Download()
        {
            confirming = false;
            askedAt = ModRuntime.Network.Now;
            try
            {
                asking = Fetch("https://github.com/" + Repository() + "/releases/download/" + latest + "/" + ModFile);
            }
            catch (Exception exception)
            {
                Fail(Texts.Pick("It could not be downloaded (", "No se pudo bajar (") + exception.Message + ").");
                return;
            }

            stage = Stage.Downloading;
            ModRuntime.Log.Info(LogCategory.General, "Update: downloading " + latest + ".");
        }

        private static void Install()
        {
            SteamDownload done = asking;
            asking = null;
            try
            {
                if (done.Error != null)
                {
                    Fail(Texts.Pick("It could not be downloaded (", "No se pudo bajar (") + done.Error + ").");
                    return;
                }

                byte[] bytes = done.Bytes;
                string hash;
                using (var sha = new SHA256Managed())
                {
                    hash = UpdateCheck.Hex(sha.ComputeHash(bytes));
                }

                if (hash != expectedHash)
                {
                    Fail(Texts.Pick("What was downloaded does not match its SHA-256.", "Lo bajado no coincide con su SHA-256."));
                    return;
                }

                string mods = ModsFolder();
                string current = Path.Combine(mods, ModFile);
                string fresh = current + ".new";
                string previous = current + ".prev";
                File.WriteAllBytes(fresh, bytes);
                if (File.Exists(previous))
                {
                    File.Delete(previous);
                }

                // The loaded mod is moved aside, not overwritten: Windows lets a file in use be renamed.
                File.Move(current, previous);
                File.Move(fresh, current);
                stage = Stage.Installed;
                ModRuntime.Log.Info(LogCategory.General, "Update: " + latest + " installed in '" + current + "' (" + bytes.Length + " bytes, SHA-256 checked); the one before is '" + previous + "'. It is used when the game starts again.");
            }
            catch (Exception exception)
            {
                Fail(Texts.Pick("It could not be installed (", "No se pudo instalar (") + exception.Message + ").");
            }
            finally
            {
                done.Dispose();
            }
        }

        private static void Fail(string why)
        {
            problem = why;
            stage = Stage.Failed;
            ModRuntime.Log.Warning(LogCategory.General, "Update: " + why);
        }

        private static SteamDownload Fetch(string url)
        {
            return new SteamDownload(url);
        }

        // Where MSCLoader keeps the mods: the mod's settings are "<Mods>/Config/Mod Settings/SummerSync".
        private static string ModsFolder()
        {
            string folder = ModRuntime.SettingsFolder;
            for (int i = 0; i < 3 && !string.IsNullOrEmpty(folder); i++)
            {
                folder = Path.GetDirectoryName(folder);
            }

            if (string.IsNullOrEmpty(folder) || !File.Exists(Path.Combine(folder, ModFile)))
            {
                throw new InvalidOperationException("no encontré " + ModFile + " en la carpeta de mods");
            }

            return folder;
        }

        private static string Repository()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(RepoResource))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("the mod does not carry '" + RepoResource + "'");
                }

                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string name = reader.ReadToEnd().Trim().TrimStart('﻿');
                    if (name.Length == 0 || name.IndexOf('/') < 0)
                    {
                        throw new InvalidOperationException("the repository '" + name + "' is not owner/name");
                    }

                    return name;
                }
            }
        }
    }
}
