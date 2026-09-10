@echo off
setlocal
chcp 932 > nul
title EC Web Shop - テスト実行

echo ==========================================================
echo  EC Web Shop  自動テスト
echo ==========================================================
echo.
echo  検証用データベース EcShopDb_Test を作り直して実行します。
echo  アプリ用の EcShopDb には影響しません。
echo.

sqllocaldb start EcShop > nul 2>&1
dotnet test "%~dp0tests\EcShop.Tests\EcShop.Tests.csproj"

echo.
pause
