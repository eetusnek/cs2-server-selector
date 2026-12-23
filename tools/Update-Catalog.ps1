# Windows maintainer utility. Review the relays.json diff and run tests before release.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$catalog = Join-Path $root 'src\Catalog.cs'
$data = Join-Path $root 'data\relays.json'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

# Compile against the current parser and embed the old list to detect a rollback.
$temp = Join-Path $PSScriptRoot ([IO.Path]::GetRandomFileName())
try {
    @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Selector;

class UpdateCatalog
{
    static void Main(string[] args)
    {
        string raw;
        var catalog = Catalog.Download(out raw);
        var json = new JavaScriptSerializer { RecursionLimit = 20 };
        var root = (Dictionary<string, object>)json.DeserializeObject(raw);
        var sites = (Dictionary<string, object>)root["pops"];
        var entries = new List<string>();
        foreach (var item in sites)
        {
            var pop = (Dictionary<string, object>)item.Value;
            string entry = "    " + json.Serialize(item.Key) + ": {\n      \"desc\": " + json.Serialize(pop["desc"]);
            var active = catalog.All.SingleOrDefault(p => p.Id == item.Key);
            if (active != null)
            {
                var rows = active.Relays.Select(r => "        " + json.Serialize(new {
                    ipv4 = r.Ip, port_range = new[] {r.Low, r.High}
                }));
                entry += ",\n      \"relays\": [\n" + String.Join(",\n", rows) + "\n      ]";
            }
            entries.Add(entry + "\n    }");
        }
        string output = "{\n  \"success\": true,\n  \"revision\": " + catalog.Revision +
                        ",\n  \"pops\": {\n" + String.Join(",\n", entries) + "\n  }\n}\n";
        Catalog.Parse(output);
        File.WriteAllText(args[0], output.Replace("\n", Environment.NewLine), new UTF8Encoding(false));
        File.Replace(args[0], args[1], null);
        Console.WriteLine("Validated revision {0}, {1} selectable sites.", catalog.Revision, catalog.All.Count);
    }
}
'@ | Set-Content -LiteralPath "$temp.cs" -Encoding ASCII
    & $compiler /nologo /target:exe /reference:System.Web.Extensions.dll "/out:$temp.exe" "/resource:$data,relays.json" $catalog "$temp.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Catalog updater compilation failed.' }
    & "$temp.exe" "$temp.json" $data
    if ($LASTEXITCODE -ne 0) { throw 'Catalog update failed. Original file retained.' }
} finally {
    Remove-Item -LiteralPath "$temp.cs", "$temp.exe", "$temp.json" -ErrorAction SilentlyContinue
}
