using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LauncherGUI.Services;
using LauncherGUI.ViewModels;
using System.Diagnostics;
using System.Text;

namespace LauncherGUI.Views
{
    /// <summary>A preview ready to show: what goes in the frame, and the one line under it.</summary>
    public sealed record Preview(Control Content, string Caption);

    /// <summary>
    /// Builds the large preview of a target: a picture's picture, a folder's contents as thumbnails, a text file's first lines, a program's icon and version, a website's preview card, or what a command will run. Disk and network work happens off the UI thread; controls are made on it.
    /// </summary>
    public static class PreviewBuilder
    {
        #region Constants
        private const int FolderItemLimit = 24;
        private const int TextByteLimit = 16 * 1024;
        private const int TextLineLimit = 120;
        private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".markdown", ".yaml", ".yml", ".json", ".xml", ".csv", ".tsv", ".log", ".ini", ".cfg", ".conf", ".toml",
            ".cs", ".csproj", ".sln", ".slnx", ".props", ".targets", ".py", ".js", ".ts", ".tsx", ".jsx", ".html", ".htm", ".css",
            ".ps1", ".psm1", ".bat", ".cmd", ".sh", ".c", ".h", ".cpp", ".hpp", ".java", ".go", ".rs", ".sql", ".lua", ".easy", ".gitignore"
        };
        #endregion

        #region Entry
        public static async Task<Preview> BuildAsync(TargetInfo info, ThumbnailService thumbnails, CancellationToken cancellation)
        {
            switch (info.Kind)
            {
                case TargetKind.Folder:
                    return await FolderAsync(info.LocalPath!, cancellation);
                case TargetKind.File:
                    return await FileAsync(info.LocalPath!, cancellation);
                case TargetKind.Program:
                    return await ProgramAsync(info.LocalPath!);
                case TargetKind.Website:
                    return await WebsiteAsync(info, thumbnails);
                case TargetKind.Command:
                    return await CommandAsync(info, cancellation);
                default:
                    return Missing(info.Target);
            }
        }
        public static Preview Empty()
            => new(CenteredText("Type a path, an address or a command"), string.Empty);
        #endregion

        #region Kinds
        private static async Task<Preview> FolderAsync(string path, CancellationToken cancellation)
        {
            (List<string> items, int folders, int files) = await Task.Run(() => ListFolder(path), cancellation);
            string caption = $"Folder · {Plural(folders, "folder")}, {Plural(files, "file")}";
            if (items.Count == 0)
                return new Preview(CenteredText("Empty folder"), caption);

            WrapPanel grid = new()
            {
                Margin = new Thickness(8),
                Orientation = Orientation.Horizontal
            };
            foreach (string item in items)
                grid.Children.Add(FolderItem(item, cancellation));
            int remaining = folders + files - items.Count;
            if (remaining > 0)
            {
                grid.Children.Add(new TextBlock
                {
                    Text = $"+{remaining} more",
                    Opacity = 0.6,
                    Margin = new Thickness(8, 24, 0, 0)
                });
            }
            ScrollViewer scroller = new()
            {
                Content = grid,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
            };
            return new Preview(scroller, caption);
        }

        private static (List<string> Items, int Folders, int Files) ListFolder(string path)
        {
            List<string> folders = [];
            List<string> files = [];
            try
            {
                foreach (string folder in Directory.EnumerateDirectories(path))
                {
                    if (!IsHidden(folder))
                        folders.Add(folder);
                }
                foreach (string file in Directory.EnumerateFiles(path))
                {
                    if (!IsHidden(file))
                        files.Add(file);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A folder we may not read shows as empty, with its counts at what was read.
            }
            folders.Sort(StringComparer.OrdinalIgnoreCase);
            files.Sort(StringComparer.OrdinalIgnoreCase);
            List<string> shown = [.. folders.Concat(files).Take(FolderItemLimit)];
            return (shown, folders.Count, files.Count);
        }

        private static bool IsHidden(string path)
        {
            string name = Path.GetFileName(path);
            if (name.StartsWith('.'))
                return true;
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                return (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static Control FolderItem(string path, CancellationToken cancellation)
        {
            bool isFolder = Directory.Exists(path);
            TargetKind kind = isFolder ? TargetKind.Folder : TargetKind.File;
            Panel picture = new()
            {
                Width = 56,
                Height = 48
            };
            picture.Children.Add(GlyphControl(kind, 30));
            StackPanel item = new()
            {
                Width = 76,
                Margin = new Thickness(2, 2, 2, 6),
                Spacing = 2
            };
            item.Children.Add(picture);
            item.Children.Add(new TextBlock
            {
                Text = Path.GetFileName(path),
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 2,
                TextWrapping = TextWrapping.Wrap
            });
            ToolTip.SetTip(item, Path.GetFileName(path));
            bool wantsPicture = OperatingSystem.IsWindows() || ThumbnailService.ImageExtensions.Contains(Path.GetExtension(path));
            if (wantsPicture)
                _ = FillPictureAsync(picture, path, 96, cancellation);
            return item;
        }

        private static async Task<Preview> FileAsync(string path, CancellationToken cancellation)
        {
            FileInfo file = new(path);
            string extension = file.Extension;
            string size = FormatSize(SafeLength(file));
            if (ThumbnailService.ImageExtensions.Contains(extension))
            {
                Bitmap? bitmap = await Task.Run(() => ThumbnailService.DecodeFile(path, 900), cancellation);
                if (bitmap != null)
                {
                    PixelSize original = await Task.Run(() => ReadPixelSize(path) ?? bitmap.PixelSize, cancellation);
                    Image image = new()
                    {
                        Source = bitmap,
                        Stretch = Stretch.Uniform,
                        Margin = new Thickness(6)
                    };
                    return new Preview(image, $"{FormatLabel(extension)} · {original.Width} × {original.Height} · {size}");
                }
            }
            string? text = await Task.Run(() => TryReadText(path), cancellation);
            if (text != null)
            {
                SelectableTextBlock block = new()
                {
                    Text = text,
                    FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace"),
                    FontSize = 11.5,
                    Margin = new Thickness(10, 8),
                    TextWrapping = TextWrapping.NoWrap
                };
                ScrollViewer scroller = new()
                {
                    Content = block,
                    HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
                };
                return new Preview(scroller, $"{FormatLabel(extension)} · {size} · {FormatDate(file)}");
            }
            Control picture = await LargePictureAsync(path, TargetKind.File, cancellation);
            return new Preview(picture, $"{FormatLabel(extension)} · {size} · {FormatDate(file)}");
        }

        private static async Task<Preview> ProgramAsync(string path)
        {
            Control picture = await LargePictureAsync(path, TargetKind.Program, CancellationToken.None);
            FileInfo file = new(path);
            List<string> details = [];
            FileVersionInfo? version = await Task.Run(() =>
            {
                try
                {
                    return FileVersionInfo.GetVersionInfo(path);
                }
                catch (Exception)
                {
                    return null;
                }
            });
            if (version != null)
            {
                if (!string.IsNullOrWhiteSpace(version.ProductName))
                    details.Add(version.ProductName.Trim());
                if (!string.IsNullOrWhiteSpace(version.CompanyName))
                    details.Add(version.CompanyName.Trim());
            }
            StackPanel card = new()
            {
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            // The preview is a fixed height, so the icon gives up some of its own to the names under it.
            if (details.Count != 0)
                picture.MaxHeight = Math.Min(picture.MaxHeight, 140);
            card.Children.Add(picture);
            foreach (string detail in details)
            {
                card.Children.Add(new TextBlock
                {
                    Text = detail,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            string versionText = version != null && !string.IsNullOrWhiteSpace(version.FileVersion) ? $" · version {version.FileVersion.Trim()}" : string.Empty;
            return new Preview(card, $"Program · {FormatSize(SafeLength(file))}{versionText}");
        }

        private static async Task<Preview> WebsiteAsync(TargetInfo info, ThumbnailService thumbnails)
        {
            string host = info.Url?.Host ?? info.Target;
            if (!thumbnails.WebPreviews || info.Url == null)
                return new Preview(GlyphCard(TargetKind.Website, host), $"Website · {host}");

            WebPreview? preview = await thumbnails.Web.GetAsync(info.Url);
            if (preview == null)
                return new Preview(GlyphCard(TargetKind.Website, host), $"Website · {host} · no preview");

            Bitmap? image = await Task.Run(() => ThumbnailService.DecodeBytes(preview.Image, 900));
            Bitmap? icon = await Task.Run(() => ThumbnailService.DecodeBytes(preview.Icon, 64));
            Grid card = new()
            {
                RowDefinitions = new RowDefinitions("*,Auto"),
                Margin = new Thickness(0)
            };
            if (image != null)
            {
                Image picture = new()
                {
                    Source = image,
                    Stretch = Stretch.UniformToFill,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                card.Children.Add(new Border
                {
                    Child = picture,
                    ClipToBounds = true
                });
            }
            else
            {
                Panel center = new();
                if (icon != null)
                {
                    center.Children.Add(new Image
                    {
                        Source = icon,
                        Width = 64,
                        Height = 64
                    });
                }
                else
                    center.Children.Add(GlyphControl(TargetKind.Website, 64));
                card.Children.Add(center);
            }
            DockPanel caption = new()
            {
                Margin = new Thickness(10, 8),
                LastChildFill = true
            };
            if (icon != null && image != null)
            {
                Image small = new()
                {
                    Source = icon,
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Top
                };
                DockPanel.SetDock(small, Dock.Left);
                caption.Children.Add(small);
            }
            StackPanel words = new()
            {
                Spacing = 2
            };
            words.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(preview.Title) ? host : preview.Title,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrWhiteSpace(preview.Description))
            {
                words.Children.Add(new TextBlock
                {
                    Text = preview.Description,
                    FontSize = 12,
                    Opacity = 0.7,
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 2,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            caption.Children.Add(words);
            Grid.SetRow(caption, 1);
            card.Children.Add(caption);
            return new Preview(card, $"Website · {host}");
        }

        private static async Task<Preview> CommandAsync(TargetInfo info, CancellationToken cancellation)
        {
            StackPanel card = new()
            {
                Margin = new Thickness(14, 12),
                Spacing = 8
            };
            card.Children.Add(Row(TargetKind.Command, info.Program ?? string.Empty, info.ProgramPath ?? "Not found on PATH", info.ProgramPath == null));
            if (info.Arguments.Length != 0)
            {
                card.Children.Add(new SelectableTextBlock
                {
                    Text = info.Arguments,
                    FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            if (info.ArgumentPath != null)
            {
                TargetInfo argument = await Task.Run(() => TargetInfo.Resolve(info.ArgumentPath), cancellation);
                Panel picture = new()
                {
                    Width = 72,
                    Height = 72,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                picture.Children.Add(GlyphControl(argument.Kind, 40));
                _ = FillPictureAsync(picture, info.ArgumentPath, 128, cancellation);
                DockPanel opens = new();
                DockPanel.SetDock(picture, Dock.Left);
                opens.Children.Add(picture);
                StackPanel words = new()
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0)
                };
                words.Children.Add(new TextBlock
                {
                    Text = $"Opens {Glyphs.Label(argument.Kind).ToLowerInvariant()}",
                    Opacity = 0.6,
                    FontSize = 12
                });
                words.Children.Add(new TextBlock
                {
                    Text = info.ArgumentPath,
                    TextWrapping = TextWrapping.Wrap
                });
                opens.Children.Add(words);
                card.Children.Add(opens);
            }
            string caption = info.ShowsOutput ? "Command · output shown below" : "Command";
            return new Preview(new ScrollViewer { Content = card }, caption);
        }

        private static Preview Missing(string target)
        {
            StackPanel card = new()
            {
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(12)
            };
            card.Children.Add(GlyphControl(TargetKind.Missing, 48));
            card.Children.Add(new TextBlock
            {
                Text = target,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Opacity = 0.7
            });
            return new Preview(card, "Not found");
        }
        #endregion

        #region Pieces
        public static Control GlyphControl(TargetKind kind, double size)
            => new Avalonia.Controls.Shapes.Path
            {
                Data = Glyphs.Shape(kind),
                Stroke = Glyphs.Brush(kind),
                StrokeThickness = 1.6,
                StrokeJoin = PenLineJoin.Round,
                StrokeLineCap = PenLineCap.Round,
                Stretch = Stretch.Uniform,
                Width = size,
                Height = size,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

        private static Control GlyphCard(TargetKind kind, string text)
        {
            StackPanel card = new()
            {
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            card.Children.Add(GlyphControl(kind, 64));
            card.Children.Add(new TextBlock
            {
                Text = text,
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = 0.7
            });
            return card;
        }

        private static Control Row(TargetKind kind, string title, string detail, bool detailIsProblem)
        {
            DockPanel row = new();
            Control glyph = GlyphControl(kind, 28);
            glyph.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(glyph, Dock.Left);
            row.Children.Add(glyph);
            StackPanel words = new();
            words.Children.Add(new TextBlock
            {
                Text = title,
                FontWeight = FontWeight.SemiBold
            });
            TextBlock detailText = new()
            {
                Text = detail,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Opacity = detailIsProblem ? 1 : 0.65
            };
            if (detailIsProblem)
                detailText.Foreground = Glyphs.Brush(TargetKind.Missing);
            words.Children.Add(detailText);
            row.Children.Add(words);
            return row;
        }

        private static async Task<Control> LargePictureAsync(string path, TargetKind kind, CancellationToken cancellation)
        {
            Bitmap? bitmap = null;
            try
            {
                bitmap = await ThumbnailService.FilePictureAsync(path, 256);
            }
            catch (Exception)
            {
                // The glyph stands in.
            }
            cancellation.ThrowIfCancellationRequested();
            if (bitmap == null)
                return GlyphControl(kind, 96);
            return new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                MaxWidth = Math.Min(256, bitmap.PixelSize.Width * 2),
                MaxHeight = 170,
                Margin = new Thickness(8)
            };
        }

        private static async Task FillPictureAsync(Panel host, string path, int size, CancellationToken cancellation)
        {
            try
            {
                Bitmap? bitmap = await ThumbnailService.FilePictureAsync(path, size);
                if (bitmap == null || cancellation.IsCancellationRequested)
                    return;
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    host.Children.Clear();
                    host.Children.Add(new Image
                    {
                        Source = bitmap,
                        Stretch = Stretch.Uniform
                    });
                });
            }
            catch (Exception)
            {
                // The glyph stays.
            }
        }

        public static Control CenteredText(string text)
            => new TextBlock
            {
                Text = text,
                Opacity = 0.55,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(16)
            };
        #endregion

        #region Helpers
        /// <summary>The first lines of a file that reads as text; null for one that does not.</summary>
        public static string? TryReadText(string path)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                byte[] buffer = new byte[TextByteLimit];
                int read = stream.Read(buffer, 0, buffer.Length);
                bool known = TextExtensions.Contains(Path.GetExtension(path));
                // A NUL byte in the first few kilobytes means binary, whatever the extension says.
                if (Array.IndexOf(buffer, (byte)0, 0, Math.Min(read, 4096)) >= 0)
                    return null;
                if (!known && read == 0)
                    return null;
                string text = new UTF8Encoding(false, false).GetString(buffer, 0, read);
                if (!known)
                {
                    int replacements = text.Count(character => character == '\uFFFD');
                    if (replacements > read / 50 + 1)
                        return null;
                }
                string[] lines = text.Replace("\r\n", "\n").Split('\n');
                string shown = string.Join("\n", lines.Take(TextLineLimit));
                if (lines.Length > TextLineLimit || stream.Length > read)
                    shown += "\n…";
                return shown;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static PixelSize? ReadPixelSize(string path)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                using Bitmap full = new(stream);
                return full.PixelSize;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static long SafeLength(FileInfo file)
        {
            try
            {
                return file.Length;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        public static string FormatSize(long bytes)
        {
            string[] units = ["bytes", "KB", "MB", "GB", "TB"];
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            return unit == 0 ? $"{bytes} bytes" : $"{value:0.#} {units[unit]}";
        }

        private static string FormatLabel(string extension)
            => extension.Length > 1 ? extension[1..].ToUpperInvariant() + " file" : "File";

        private static string FormatDate(FileInfo file)
        {
            try
            {
                return "modified " + file.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static string Plural(int count, string noun)
            => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
        #endregion
    }
}
