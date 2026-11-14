<#
    win-x64 단일 실행 파일을 게시하고 릴리스 zip(RestaurantPOS-win-x64.zip)을 만든다.
    로컬 appsettings.json(결제 키 등)이 섞이지 않도록 깨끗한 clone에서 실행한다.

    사용: pwsh build/package-release.ps1 [-Output <폴더>]
#>
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\artifacts')
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$wpf = Join-Path $root 'RestaurantPOS.WPF'

if (Test-Path (Join-Path $wpf 'appsettings.json')) {
    throw 'RestaurantPOS.WPF/appsettings.json이 있습니다. 결제 키가 함께 나가지 않도록 깨끗한 clone에서 실행하세요.'
}

# 이전 게시 결과 위에 덮어쓰면 실행 파일 옆에 둘 파일이 빠질 수 있어 비우고 시작한다.
$publish = Join-Path $wpf 'bin\publish\win-x64'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

dotnet publish $wpf -p:PublishProfile=win-x64
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish에 실패했습니다.' }

$outDir = (New-Item -ItemType Directory -Force $Output).FullName
$stage = Join-Path $outDir 'RestaurantPOS'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'licenses') | Out-Null

# 실행 파일, 실행 파일 옆에 두는 리소스(토스 결제창 페이지, 아이콘), 설정 템플릿, 안내문
Copy-Item (Join-Path $publish 'RestaurantPOS.WPF.exe') $stage
Copy-Item (Join-Path $publish 'Resources') $stage -Recurse
Copy-Item (Join-Path $wpf 'appsettings.template.json') $stage
Copy-Item (Join-Path $PSScriptRoot 'release-readme.txt') (Join-Path $stage '읽어보기.txt')

# 실행 파일에 포함한 글꼴(Pretendard, SIL OFL 1.1)은 라이선스 전문을 함께 배포해야 한다.
Copy-Item (Join-Path $wpf 'Resources\Fonts\Pretendard-OFL.txt') (Join-Path $stage 'licenses')

# 실행 파일에 들어간 NuGet 패키지의 라이선스 목록(패키지 nuspec 기준)
$deps = Get-Content (Join-Path $wpf 'bin\Release\net10.0-windows\win-x64\RestaurantPOS.WPF.deps.json') -Raw | ConvertFrom-Json
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
$notices = @(
    'RestaurantPOS에 포함된 서드파티 구성 요소',
    '',
    '.NET 런타임과 WPF (Microsoft, MIT): https://github.com/dotnet/runtime, https://github.com/dotnet/wpf',
    'Pretendard 글꼴 (SIL Open Font License 1.1): licenses/Pretendard-OFL.txt',
    ''
)
$packages = $deps.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' } | Sort-Object Name
foreach ($package in $packages) {
    $id, $version = $package.Name -split '/'
    $nuspec = Join-Path $nuget "$($id.ToLowerInvariant())\$version\$($id.ToLowerInvariant()).nuspec"
    if (-not (Test-Path $nuspec)) { continue }
    [xml]$xml = Get-Content $nuspec -Raw
    $meta = $xml.package.metadata
    $license = if ($meta.license) { "$($meta.license.'#text') ($($meta.license.type))" } elseif ($meta.licenseUrl) { $meta.licenseUrl } else { '패키지 참조' }
    $notices += "$id $version"
    $notices += "  License: $license"
    if ($meta.projectUrl) { $notices += "  Project: $($meta.projectUrl)" }
    if ($meta.copyright) { $notices += "  $($meta.copyright)" }
    $notices += ''
}
Set-Content -Path (Join-Path $stage 'licenses\THIRD-PARTY-NOTICES.txt') -Value $notices -Encoding utf8

$zip = Join-Path $outDir 'RestaurantPOS-win-x64.zip'
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
Get-Item $zip | Select-Object FullName, Length
