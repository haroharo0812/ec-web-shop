@echo off
setlocal
chcp 932 > nul
title EC Web Shop

echo ==========================================================
echo  EC Web Shop  製品販売サイト（ローカル検証用）
echo ==========================================================
echo.

where dotnet > nul 2>&1
if errorlevel 1 (
    echo [エラー] dotnet コマンドが見つかりません。.NET 10 SDK をインストールしてください。
    pause
    exit /b 1
)

echo 専用 SQL Server インスタンス "EcShop" を確認しています...
sqllocaldb info EcShop > nul 2>&1
if errorlevel 1 (
    echo   見つかりません。作成します。
    sqllocaldb create EcShop -s
    if errorlevel 1 (
        echo [エラー] インスタンスの作成に失敗しました。setup-database.cmd を実行してください。
        pause
        exit /b 1
    )
) else (
    sqllocaldb start EcShop > nul 2>&1
)
echo   準備できました。
echo.

echo アプリを起動します。初回はビルドと初期データ投入のため 1 分ほどかかります。
echo.
echo   ショップ　　: http://localhost:5280/
echo   管理画面　　: http://localhost:5280/admin
echo.
echo   会員　　　　: taro@example.com / Passw0rd!
echo   管理者　　　: admin / Admin#12345
echo.
echo 終了するには、このウィンドウで Ctrl + C を押してください。
echo ----------------------------------------------------------
echo.

start "" http://localhost:5280/
dotnet run --project "%~dp0src\EcShop.Web\EcShop.Web.csproj" --launch-profile "EcShop (HTTP only)"

pause
