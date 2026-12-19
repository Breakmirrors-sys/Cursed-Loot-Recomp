# Fixes the patterns ILSpy writes that do not compile as C#. Runs over every .cs file in -Path.
param([Parameter(Mandatory)][string]$Path)

$files = Get-ChildItem -Recurse -LiteralPath $Path -Filter *.cs
foreach ($f in $files) {
    $t = [IO.File]::ReadAllText($f.FullName)
    $o = $t
    # ((Type)(ref x))  ->  x
    do {
        $prev = $t
        $t = [regex]::Replace($t, '\(\([\w\.<>]+\)\(ref ([^()]+(?:\([^()]*\))?[^()]*)\)\)', '$1')
    } while ($t -ne $prev)
    # Base constructor call written as a statement: dropped (the implicit base() does it).
    $t = [regex]::Replace($t, '\r?\n\s*\(\(Game\)this\)\._002Ector\(\);', '')
    # x._002Ector(args)  ->  x = new(args)
    $t = [regex]::Replace($t, '(\b[\w\.\[\]]+)\._002Ector\(', '$1 = new(')
    # ((Game)this).Update(...) inside an override  ->  base.Update(...)
    $t = [regex]::Replace($t, '\(\((Game|DrawableGameComponent|GameComponent)\)this\)\.(Initialize|Update|Draw|LoadContent|UnloadContent|BeginRun|EndRun|OnExiting|OnActivated|OnDeactivated|BeginDraw|EndDraw|Dispose)\(', 'base.$2(')
    if ($t -ne $o) { [IO.File]::WriteAllText($f.FullName, $t) }
}
