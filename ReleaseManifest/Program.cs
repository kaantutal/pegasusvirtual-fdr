using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using PegasusFDR;

var root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
var notes = args.Length > 1 ? args[1] : "Custom cockpit compatibility beta: explicit parking and door confirmations for supported ToLiss, Zibo, LevelUp, FSLabs and PMDG models; conservative telemetry scoring and sample continuity checks. Simulator validation pending.";
var version = XDocument.Load(Path.Combine(root, "Client", "PegasusFDR.csproj")).Descendants("Version").Single().Value;
if (!System.Version.TryParse(version, out var v) || v.Build < 0 || v.Revision >= 0 || v.ToString(3) != version)
    throw new InvalidDataException("Invalid version.");
var name = $"PegasusFDR-{version}-Setup.exe";
var folder = Path.Combine(root, "installer-output");
var path = Path.Combine(folder, name);
using var installer = File.OpenRead(path);
if (installer.Length <= 0 || installer.Length > UpdateManifest.MaxInstallerBytes) throw new InvalidDataException("Invalid installer size.");
var json = JsonSerializer.Serialize(new { version, file = name, size = installer.Length, sha256 = Convert.ToHexString(SHA256.HashData(installer)).ToLowerInvariant(), notes }, new JsonSerializerOptions { WriteIndented = true });
_ = UpdateManifest.Parse(json);
var manifest = Path.Combine(folder, "version.json");
File.WriteAllText(manifest + ".tmp", json);
File.Move(manifest + ".tmp", manifest, true);
Console.WriteLine("Release manifest generated: " + manifest);
