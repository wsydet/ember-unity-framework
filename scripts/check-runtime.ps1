# Run in PowerShell 7. Parse player declarations without compiling or loading the project.
[CmdletBinding()]
param([switch]$UpdateApi, [switch]$SelfTest)
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$root = Join-Path (Split-Path $PSScriptRoot) 'Packages/com.ember'
$baseline = Join-Path $PSScriptRoot 'runtime-api.sha256'
$issues = [Collections.Generic.List[string]]::new()

function Test-RuntimeReference([string]$name, [string]$location) {
    if ($name -cmatch '^(Game|Assembly-CSharp|UnityEditor)(\.|-|$)|(^|\.)Editor(\.|$)') {
        $issues.Add("$location references $name")
    }
}

function Get-ApiDigest([string]$source, [string]$path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $syntax = $tree.GetRoot()
    $members = [Collections.Generic.List[string]]::new()
    $references = $source -cmatch '\b(?:UnityEditor|Game)\b'
    $stack = [Collections.Generic.Stack[object]]::new()
    $stack.Push($syntax)
    while ($stack.Count) {
        $node = $stack.Pop()
        if ($references -or $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax]) {
            foreach ($child in $node.ChildNodes()) { $stack.Push($child) }
        }
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
            $node.Identifier.ValueText -cin 'Game','UnityEditor') {
            if ($node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax] -or
                ($node.Parent.Kind().ToString() -eq "QualifiedName" -and $node.Parent.Left -eq $node) -or
                ($node.Parent.Kind().ToString() -eq "SimpleMemberAccessExpression" -and $node.Parent.Expression -eq $node) -or
                ($node.Parent.Kind().ToString() -eq "AliasQualifiedName" -and $node.Parent.Alias.ToString() -eq "global")) {
                Test-RuntimeReference $node.Identifier.ValueText "$path line $($node.GetLocation().GetLineSpan().StartLinePosition.Line + 1)"
            }
        }
        if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]) { continue }
        if ($node.Modifiers.ToString() -notmatch '\b(public|protected)\b' -and
            $node.Parent.Kind().ToString() -notin 'InterfaceDeclaration','EnumDeclaration') { continue }
        $scope = @()
        for ($parent = $node.Parent; $parent; $parent = $parent.Parent) {
            if ($parent.Name) { $scope += $parent.Name.ToString() }
            elseif ($parent.Identifier) { $scope += $parent.Identifier.Text }
        }
        $tokens = foreach ($part in $node.ChildNodesAndTokens()) {
            $child = $part.AsNode()
            if ($child -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -or
                $child -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] -or
                $child -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorInitializerSyntax]) { continue }
            if ($child -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArrowExpressionClauseSyntax]) {
                if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.BasePropertyDeclarationSyntax]) { 'get' }
                continue
            }
            if ($child -is [Microsoft.CodeAnalysis.CSharp.Syntax.AccessorListSyntax]) {
                foreach ($a in $child.Accessors) { $a.Modifiers.ToString().Trim() + $a.Keyword.Text }
            } elseif ($child) {
                foreach ($token in $child.DescendantTokens()) { $token.Text }
            } elseif ($part.ToString() -notin ';','{','}') { $part.ToString() }
        }
        $members.Add(($scope -join '/') + ':' + ($tokens -join ' '))
    }
    if ($members.Count) {
        $bytes = [Text.Encoding]::UTF8.GetBytes(($members -join "`n"))
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
    }
}

if ($SelfTest) {
    $one = Get-ApiDigest 'using Game.Player; public class A {public int F() => 1;}' 'bad.cs'
    $two = Get-ApiDigest "using UnityEditor;`npublic class A {public long F() => 1;}" 'editor.cs'
    Test-RuntimeReference 'Ember.Core.Editor' 'bad.asmdef'
    if ($issues.Count -ne 3 -or !$one -or $one -eq $two) { throw 'Negative controls failed' }
    $issues
    'Detected API change A.F int -> long'
    exit 0
}

$files = Get-ChildItem $root -Recurse -File -Include *.cs,*.asmdef |
    Where-Object { $_.FullName -notmatch '~[\\/]' }
$names = @{}
foreach ($file in $files) {
    if ($file.Extension -ne '.asmdef') { continue }
    $asm = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $meta = Get-Content -LiteralPath ($file.FullName + '.meta') -Raw
    if ($meta -match '(?m)^guid: (\w+)') { $names["GUID:$($Matches[1])"] = $asm.name }
}
$actual = foreach ($file in $files) {
    $path = [IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
    if ($path -notmatch '/Runtime/' -or $path -match '/(Editor|Tests)/') { continue }
    Write-Verbose $path
    $source = [IO.File]::ReadAllText($file.FullName)
    if ($file.Extension -eq '.asmdef') {
        foreach ($ref in ($source | ConvertFrom-Json).references) {
            if ($ref.StartsWith('GUID:') -and !$names[$ref]) { $issues.Add("$path unresolved $ref") }
            Test-RuntimeReference ($names[$ref] ?? $ref) $path
        }
    } elseif ($path -notlike 'UniTask/*') {
        $hash = Get-ApiDigest $source $path
        if ($hash) { "$hash  $path" }
    }
}
if ($issues.Count) { throw ($issues -join "`n") }
if (!$actual) { throw 'Missing Runtime sources' }
if ($UpdateApi) { $actual | Sort-Object | Set-Content $baseline -Encoding utf8NoBOM }
$diff = Compare-Object (Get-Content $baseline) $actual -CaseSensitive
if ($diff) { $diff | Format-Table -AutoSize | Out-String -Width 400; throw 'Runtime API changed. Review declarations before -UpdateApi.' }
"PASS Runtime boundaries and API ($($actual.Count) files)"
