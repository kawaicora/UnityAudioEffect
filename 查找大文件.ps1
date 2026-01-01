<#
.SYNOPSIS
查找指定目录下大于100MB的文件，自动跳过.gitignore中配置的忽略项
.DESCRIPTION
适配Unity项目，先读取.gitignore规则，再扫描大文件，避免检测缓存/无用文件
.PARAMETER TargetPath
要扫描的目标目录（默认：当前脚本所在目录）
.PARAMETER SizeThresholdMB
文件大小阈值（默认：100MB，可自定义）
.EXAMPLE
.\查找大文件.ps1  # 扫描当前目录，找>100MB的文件
.EXAMPLE
.\查找大文件.ps1 -TargetPath "D:\UnityProject\AudioManager" -SizeThresholdMB 50  # 扫描指定目录，找>50MB的文件
#>

param (
    [Parameter(Mandatory = $false)]
    [string]$TargetPath = $PWD.Path,  # 默认当前目录
    [Parameter(Mandatory = $false)]
    [double]$SizeThresholdMB = 100    # 默认阈值100MB
)

# --------------- 步骤1：读取.gitignore规则 ---------------
$gitIgnorePath = Join-Path -Path $TargetPath -ChildPath ".gitignore"
$ignorePatterns = @()

if (Test-Path -Path $gitIgnorePath -PathType Leaf) {
    Write-Host "✅ 找到.gitignore文件，路径：$gitIgnorePath" -ForegroundColor Green
    # 读取.gitignore，过滤注释/空行，提取有效忽略规则
    $ignorePatterns = Get-Content -Path $gitIgnorePath | Where-Object {
        $_ -notmatch '^\s*#' -and $_ -notmatch '^\s*$'  # 跳过注释行、空行
    } | ForEach-Object {
        # 清理规则中的空格，统一路径分隔符（Windows用\，Git用/，这里兼容）
        $pattern = $_.Trim().Replace('/', '\')
        # 处理通配符（如Library/ 匹配Library目录下所有文件）
        if ($pattern.EndsWith('\')) {
            $pattern += "*"
        }
        return $pattern
    }
    Write-Host "🔍 解析到.gitignore忽略规则数量：$($ignorePatterns.Count)" -ForegroundColor Cyan
}
else {
    Write-Warning "⚠️ 未找到.gitignore文件，将扫描所有文件"
}

# --------------- 步骤2：扫描大文件并跳过忽略项 ---------------
Write-Host "`n🚀 开始扫描目录：$TargetPath 中大于 $SizeThresholdMB MB 的文件..." -ForegroundColor Cyan

# 递归获取所有文件，过滤大小阈值
$largeFiles = @()
Get-ChildItem -Path $TargetPath -Recurse -File | ForEach-Object {
    # 计算文件大小（保留2位小数）
    $sizeMB = [math]::Round($_.Length / 1MB, 2)
    # 只处理超过阈值的文件
    if ($sizeMB -gt $SizeThresholdMB) {
        # 获取文件相对路径（相对于目标目录）
        $relativePath = $_.FullName.Replace($TargetPath, "").TrimStart('\')
        
        # 判断是否匹配.gitignore忽略规则
        $isIgnored = $false
        foreach ($pattern in $ignorePatterns) {
            if ($relativePath -like $pattern) {
                $isIgnored = $true
                break
            }
        }
        
        # 仅返回未被忽略的大文件
        if (-not $isIgnored) {
            $largeFiles += [PSCustomObject]@{
                FullName      = $_.FullName
                SizeMB        = $sizeMB
                RelativePath  = $relativePath  # 新增：相对路径（方便配置LFS）
            }
        }
    }
}

# --------------- 步骤3：输出结果 ---------------
if ($largeFiles.Count -eq 0) {
    Write-Host "`n✅ 未找到大于 $SizeThresholdMB MB 的未忽略文件" -ForegroundColor Green
}
else {
    Write-Host "`n🔥 找到 $($largeFiles.Count) 个大于 $SizeThresholdMB MB 的未忽略文件：" -ForegroundColor Red
    $largeFiles | Format-Table -AutoSize FullName, SizeMB, RelativePath
    
    # 额外输出：可直接用于Git LFS追踪的命令（复制即用，修复引号转义）
    Write-Host "`n📝 以下是可直接执行的Git LFS追踪命令：" -ForegroundColor Yellow
    foreach ($file in $largeFiles) {
        # 修复引号转义：用单引号包裹路径，避免双引号冲突
        Write-Host "git lfs track '$($file.RelativePath)'"
    }
}