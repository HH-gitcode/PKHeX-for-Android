function Device { & $Adb -s $Serial @args; if ($LASTEXITCODE) { throw "ADB 命令失败：$args" } }
function Nodes {
    for ($attempt=0; $attempt -lt 3; $attempt++) {
        $result=& $Adb -s $Serial shell uiautomator dump /data/local/tmp/pocket-qa-ui.xml 2>&1
        # MuMu can exit 139 after it reports a successful dump.
        if ("$result" -match 'dumped to:') {
            [xml]$tree=Device exec-out cat /data/local/tmp/pocket-qa-ui.xml
            return $tree.SelectNodes('//node')
        }
        Start-Sleep -Milliseconds 500
    }
    throw "无法读取模拟器界面：$result"
}
function FindControl([string]$pattern) {
    Nodes | Where-Object { $_.text -like $pattern -or $_.'content-desc' -like $pattern } | Select-Object -First 1
}
function Press($node) {
    $coords=[regex]::Matches($node.bounds,'\d+')
    $x=[int](([int]$coords[0].Value+[int]$coords[2].Value)/2)
    $y=[int](([int]$coords[1].Value+[int]$coords[3].Value)/2)
    Device shell input tap $x $y
    Start-Sleep -Milliseconds 300
}
function Tap([string]$pattern) {
    for ($attempt=0;$attempt -lt 3;$attempt++) {
        $node=FindControl $pattern
        if ($node) { Press $node; return }
    }
    throw "未找到控件 $pattern"
}
function SearchId([int]$value) {
    $inputBox=Nodes | Where-Object {$_.class -eq 'android.widget.EditText'} | Select-Object -First 1
    if (!$inputBox) {throw '未找到搜索框'}
    Press $inputBox
    Device shell input text $value
}
function LaunchQA {
    Device shell am force-stop io.github.pocketeditor.qa
    $component=(Device shell cmd package resolve-activity --brief io.github.pocketeditor.qa | Select-Object -Last 1).Trim()
    Device shell am start -W -f 0x10008000 -n $component | Out-Null
    Start-Sleep -Seconds 1
}
