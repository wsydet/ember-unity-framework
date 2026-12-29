param([switch]$Check)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$sourceRoot = Join-Path $repoRoot '.agents/skills'
$outputRoot = Join-Path $repoRoot 'Packages/com.ember/AISkills~'
$sourceCommit = (& git -C $repoRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $sourceCommit -notmatch '^[0-9a-f]{40,64}$') { throw 'Cannot resolve source commit.' }
$dirty = & git -C $repoRoot status --porcelain --untracked-files=all -- .agents/skills
if ($LASTEXITCODE -ne 0) { throw 'Cannot check generic skill source status.' }
if ($dirty) { throw 'Commit generic skill source changes before generating a traceable release bundle.' }

function Assert-SafePath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (!$full.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw "Path escaped repository: $Path" }
    for ($cursor = $full; $cursor -ne $repoRoot; $cursor = Split-Path -Parent $cursor) {
        $entry = Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue
        if ($entry -and ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Linked path is unsupported: $cursor" }
    }
}

# Read Git's binary protocol directly. PowerShell's native-command pipeline decodes
# stdout as text (and differs between 5.1 and 7), so it cannot transport blob bytes.
function Get-CommittedFiles([string]$Commit, [string[]]$Paths) {
    $result = [Collections.Generic.Dictionary[string, byte[]]]::new([StringComparer]::Ordinal)
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = 'git'
    $info.Arguments = 'cat-file --batch'
    $info.WorkingDirectory = $repoRoot
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    $started = $false
    try {
        $process.Start() | Out-Null
        $started = $true
        $errors = $process.StandardError.ReadToEndAsync()
        $inputStream = $process.StandardInput.BaseStream
        $stream = $process.StandardOutput.BaseStream
        foreach ($path in $Paths) {
            if ($path -match '[\r\n]') { throw 'Line breaks in skill paths are unsupported.' }
            $request = [Text.Encoding]::UTF8.GetBytes($Commit + ':.agents/skills/' + $path + "`n")
            $inputStream.Write($request, 0, $request.Length)
            $inputStream.Flush()
            $header = [Text.StringBuilder]::new()
            while (($value = $stream.ReadByte()) -ne 10) {
                if ($value -lt 0) { throw "Incomplete Git blob header: $path" }
                $header.Append([char]$value) | Out-Null
            }
            if ($header.ToString() -notmatch '^[0-9a-f]{40,64} blob ([0-9]+)$') { throw "Cannot read committed skill file: $path ($header)" }
            $bytes = [byte[]]::new([int]$Matches[1])
            $offset = 0
            while ($offset -lt $bytes.Length) {
                $read = $stream.Read($bytes, $offset, $bytes.Length - $offset)
                if ($read -eq 0) { throw "Incomplete Git blob: $path" }
                $offset += $read
            }
            if ($stream.ReadByte() -ne 10) { throw "Invalid Git blob separator: $path" }
            $result.Add($path, $bytes)
        }
        $inputStream.Close()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "Cannot read Git blobs: $($errors.Result)" }
    } finally {
        if ($started) {
            $process.StandardInput.BaseStream.Close()
            if (!$process.HasExited -and !$process.WaitForExit(1000)) { $process.Kill(); $process.WaitForExit() }
        }
        $process.Dispose()
    }
    return ,$result
}

function Get-BytesHash([byte[]]$Bytes) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($algorithm.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $algorithm.Dispose() }
}

function ConvertTo-JsonString([string]$Value) {
    # Keep manifest bytes identical across PowerShell 5.1/7 and OS newlines.
    return '"' + [regex]::Replace($Value, '[\x00-\x1f"\\]', {
        param($match)
        switch ([int][char]$match.Value) {
            34 { '\"' }
            92 { '\\' }
            default { '\u' + ([int][char]$match.Value).ToString('x4') }
        }
    }) + '"'
}

function Read-Utf8Json([string]$Path) {
    Assert-SafePath $Path
    return ([Text.UTF8Encoding]::new($false, $true)).GetString([IO.File]::ReadAllBytes($Path)).TrimStart([char]0xfeff) | ConvertFrom-Json
}

function Test-LegacyTextCheckout([string]$Path, [byte[]]$Source, [byte[]]$Bundle) {
    # Older builders copied checkout bytes. Validate the old manifest's raw hash
    # separately, then allow CRLF/LF only for declared or known UTF-8 text files.
    $attribute = & git -C $repoRoot check-attr text -- ('.agents/skills/' + $Path)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read source text attribute: $Path" }
    $text = $attribute -replace '^.*: text: ', ''
    if ($text -eq 'unset') { return $false }
    if ($text -notin @('set', 'auto') -and [IO.Path]::GetExtension($Path) -notin @('.json', '.md', '.yaml', '.yml', '.py', '.ps1', '.cs', '.txt', '.sh', '.toml')) { return $false }
    if ($Source -contains 0 -or $Bundle -contains 0) { return $false }
    $utf8 = [Text.UTF8Encoding]::new($false, $true)
    try {
        # GetString deliberately preserves a BOM: only CRLF may differ.
        return [string]::Equals($utf8.GetString($Source).Replace("`r`n", "`n"), $utf8.GetString($Bundle).Replace("`r`n", "`n"), [StringComparison]::Ordinal)
    } catch [Text.DecoderFallbackException] { return $false }
}

function Get-SafeFiles([string]$Directory) {
    Assert-SafePath $Directory
    foreach ($item in Get-ChildItem -LiteralPath $Directory -Force) {
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Linked source is unsupported: $($item.FullName)" }
        if ($item.PSIsContainer) { Get-SafeFiles $item.FullName } else { $item.FullName }
    }
}
Assert-SafePath (Join-Path $sourceRoot 'catalog.json')
Assert-SafePath $outputRoot
$catalogBytes = (Get-CommittedFiles $sourceCommit @('catalog.json'))['catalog.json']
$catalog = ([Text.UTF8Encoding]::new($false, $true)).GetString($catalogBytes).TrimStart([char]0xfeff) | ConvertFrom-Json
if ($catalog.schemaVersion -ne 1) { throw 'Framework bundle requires the generic schema v1 catalog.' }
$paths = [Collections.Generic.List[string]]::new()
$paths.Add('catalog.json')
$ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($skill in $catalog.skills) {
    if ($skill.id -notmatch '^[a-z0-9][a-z0-9-]{0,63}$' -or !$ids.Add($skill.id) -or $skill.templateId) { throw 'Invalid or duplicate generic skill ID.' }
    $directory = Join-Path $sourceRoot $skill.id
    foreach ($file in Get-SafeFiles $directory) { $paths.Add($file.Substring($sourceRoot.Length + 1).Replace('\', '/')) }
}
$sortedPaths = $paths.ToArray()
[Array]::Sort($sortedPaths, [StringComparer]::Ordinal)
$contents = Get-CommittedFiles $sourceCommit $sortedPaths
if ($ids.Contains('ember-dev-workflow')) {
    $dialog = 'ember-dev-workflow/scripts/codex_dialog.py'
    $tool = Join-Path $repoRoot 'Packages/com.ember/Tools~/codex_dialog.py'
    Assert-SafePath $tool
    if (!$contents.ContainsKey($dialog) -or !(Test-Path -LiteralPath $tool -PathType Leaf)) {
        throw 'Missing workflow dialog helper in skill source or package Tools~.'
    }
    $toolBytes = [IO.File]::ReadAllBytes($tool)
    if ((Get-BytesHash $contents[$dialog]) -ne (Get-BytesHash $toolBytes) -and
        !(Test-LegacyTextCheckout $dialog $contents[$dialog] $toolBytes)) {
        throw 'Sync Packages/com.ember/Tools~/codex_dialog.py from the ember-dev-workflow skill before release.'
    }
}
$fingerprints = @($sortedPaths | ForEach-Object {
    [ordered]@{ path = $_; sha256 = Get-BytesHash $contents[$_] }
})
if ($Check) {
    $manifest = Read-Utf8Json (Join-Path $outputRoot 'bundle.json')
    if ($manifest.schemaVersion -ne 1 -or $manifest.generatedBy -ne 'Ember AI Skill Bundle') { throw 'Invalid bundle manifest.' }
    # The recorded commit is the source baseline, not necessarily the later packaging commit.
    if ($manifest.sourceCommit -notmatch '^[0-9a-f]{40,64}$') { throw 'Invalid bundle source commit.' }
    $recordedType = & git -C $repoRoot cat-file -t $manifest.sourceCommit
    if ($LASTEXITCODE -ne 0 -or $recordedType -ne 'commit') { throw 'Bundle sourceCommit must name an existing commit.' }
    $recorded = Get-CommittedFiles $manifest.sourceCommit $sortedPaths
    foreach ($path in $sortedPaths) {
        if ((Get-BytesHash $recorded[$path]) -ne (Get-BytesHash $contents[$path])) { throw "Recorded bundle source differs: $path" }
    }
    $manifestHashes = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    foreach ($file in $manifest.files) {
        if ($file.sha256 -notmatch '^[0-9a-f]{64}$') { throw 'Invalid bundle file hash.' }
        $manifestHashes.Add($file.path, $file.sha256)
    }
    if ($manifestHashes.Count -ne $fingerprints.Count) { throw 'Bundle source differs. Regenerate before publishing.' }
    $bundleFiles = @(Get-SafeFiles $outputRoot)
    if ($bundleFiles.Count -ne $fingerprints.Count + 1) { throw 'Bundle contains missing or extra files.' }
    foreach ($file in $fingerprints) {
        if (!$manifestHashes.ContainsKey($file.path)) { throw "Bundle source differs: $($file.path)" }
        $bundlePath = Join-Path $outputRoot ('skills/' + $file.path)
        $bundleBytes = [IO.File]::ReadAllBytes($bundlePath)
        $hash = Get-BytesHash $bundleBytes
        if ($hash -ne $manifestHashes[$file.path]) { throw "Bundle content changed: $($file.path)" }
        if ($hash -ne $file.sha256 -and !(Test-LegacyTextCheckout $file.path $contents[$file.path] $bundleBytes)) {
            throw "Bundle source differs: $($file.path). Regenerate before publishing."
        }
    }
    Write-Output "Verified $($catalog.skills.Count) bundled framework skills, $($fingerprints.Count) files."
    exit 0
}
$stage = Join-Path $repoRoot ('.utmp/ai-skill-bundle-' + [Guid]::NewGuid().ToString('N'))
Assert-SafePath $stage
foreach ($file in $fingerprints) {
    $target = Join-Path $stage ('skills/' + $file.path)
    [IO.Directory]::CreateDirectory((Split-Path -Parent $target)) | Out-Null
    [IO.File]::WriteAllBytes($target, $contents[$file.path])
}
$fileJson = @($fingerprints | ForEach-Object { '{"path":' + (ConvertTo-JsonString $_.path) + ',"sha256":"' + $_.sha256 + '"}' })
$manifestJson = '{"schemaVersion":1,"generatedBy":"Ember AI Skill Bundle","sourceCommit":"' + $sourceCommit + '","files":[' + ($fileJson -join ',') + "]}`n"
[IO.File]::WriteAllText((Join-Path $stage 'bundle.json'), $manifestJson, [Text.UTF8Encoding]::new($false))
if (Test-Path -LiteralPath $outputRoot) {
    $existing = Read-Utf8Json (Join-Path $outputRoot 'bundle.json')
    if ($existing.generatedBy -ne 'Ember AI Skill Bundle') { throw 'Refusing to replace an unmanaged output directory.' }
    # Keep previous generated output in the repository temporary area; never recursively delete source.
    $resolvedOutput = [IO.Path]::GetFullPath($outputRoot)
    if ($resolvedOutput -ne [IO.Path]::GetFullPath((Join-Path $repoRoot 'Packages/com.ember/AISkills~'))) { throw 'Output escaped package directory.' }
    Move-Item -LiteralPath $resolvedOutput -Destination ($stage + '-previous')
}
Move-Item -LiteralPath $stage -Destination $outputRoot
Write-Output "Generated $($catalog.skills.Count) framework skills from $sourceCommit into $outputRoot"
