param(
    [Parameter(Mandatory)][string]$WhiteSave,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Serial = '127.0.0.1:16384',
    [string]$Adb = 'C:/Program Files (x86)/Android/android-sdk/platform-tools/adb.exe'
)
# Exercises the Chinese UI and the Android system file picker in the isolated QA app.
$ErrorActionPreference = 'Stop'
if ($Serial -notmatch '^127\.0\.0\.1:\d+$') { throw '此测试只针对本机模拟器。' }
$tag = [Guid]::NewGuid().ToString('N').Substring(0,8)
$folder = 'PKHeX-QA'
$inputName = "White-$tag.sav"
$outputName = "White-$tag-edited.sav"
[void][IO.Directory]::CreateDirectory($OutputDirectory)
. (Join-Path $PSScriptRoot 'MuMuControls.ps1')
function SaveDialog {
    Tap '保存'
    if (FindControl '保存到下载') { Tap '保存到下载' }
    if (FindControl '操作未完成') {throw ((Nodes | Where-Object text | ForEach-Object text) -join ' ')}
}
function Fetch([string]$name,[string]$local) {
    foreach ($dir in @('/sdcard/Download/PKHeX',"/sdcard/Download/$folder",'/sdcard/Download')) {
        $path="$dir/$name"
        & $Adb -s $Serial shell test -s $path
        if (!$LASTEXITCODE) { Device pull $path (Join-Path $OutputDirectory $local); return }
    }
    throw "未找到非空导出文件 $name"
}
& $Adb connect $Serial | Out-Null
Device shell mkdir -p "/sdcard/Download/$folder"
Device push $WhiteSave "/sdcard/Download/$folder/$inputName"
Device shell am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d "file:///sdcard/Download/$folder/$inputName" | Out-Null
LaunchQA
Tap '打开存档'
Tap '显示根目录'
$downloads = Nodes | Where-Object { $_.text -eq '下载' } | Select-Object -Last 1
Press $downloads
Tap $folder
if (!(FindControl $inputName)) {
    Tap '搜索'
    Device shell input text $inputName
    Device shell input keyevent 66
}
Tap $inputName
Tap '存档工具'; Tap '全存档合法性检查'
if (!(FindControl '全存档 · 87 只')) {throw '全存档检查数量不符'}
Tap '盒子 1 · 1 · 石丸子 · 未通过'; Tap '完整报告'
if (!(FindControl '*非法*')) {throw '缺少中文非法原因'}
Tap '关闭'
Tap '盒子  24*'; Tap '08　*'; Tap '空位 1'; Tap '从相遇模板创建'
SearchId 506; Tap '小约克'; SearchId 20; Tap '白'
Tap 'Wild Encounter (W) Grass · 1号道路 · Lv.2*'
if (!(FindControl '合法性 · 通过*')) {throw '相遇模板未通过检查'}
Tap '应用到当前位置'; Tap '导出存档副本'; Tap '选择其他位置'; SaveDialog
Fetch $outputName 'mumu-white.sav'
Write-Output 'PASS: 87 成员整档报告、相遇生成、写入盒子 8、导出存档副本'
LaunchQA
Tap '创建宝可梦'; SearchId 20; Tap '白'; Tap 'ENG (English)'; Tap '从空白创建'
SearchId 506; Tap '小约克'
Tap '导出单只文件'
if (FindControl '仍然导出') {Tap '仍然导出'}
$prior=@(& $Adb -s $Serial shell ls /sdcard/Download/PKHeX 2>$null)
Tap '保存到下载/PKHeX'
if (FindControl '操作未完成') {throw '单只文件导出失败'}
$files=Device shell ls -t /sdcard/Download/PKHeX
$added=@($files | Where-Object {$_.TrimEnd() -like '*.pk5' -and $_ -notin $prior})
if ($added.Count -ne 1) { throw '未找到本次导出的 PK5 文件' }
Device pull "/sdcard/Download/PKHeX/$($added[0].TrimEnd())" (Join-Path $OutputDirectory 'mumu-created.pk5')
Write-Output 'PASS: 独立创建并导出 PK5'
