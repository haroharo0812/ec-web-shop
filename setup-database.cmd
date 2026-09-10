@echo off
setlocal
chcp 932 > nul
title EC Web Shop - データベースの準備

echo ==========================================================
echo  EC Web Shop  専用 SQL Server インスタンスの準備
echo ==========================================================
echo.
echo  この製品専用の SQL Server LocalDB インスタンス "EcShop" を
echo  新規に作成します。既存のインスタンス（SQLEXPRESS など）は
echo  一切使用しません。
echo.

where sqllocaldb > nul 2>&1
if errorlevel 1 (
    echo [エラー] sqllocaldb コマンドが見つかりません。
    echo         SQL Server Express LocalDB をインストールしてください。
    goto :failed
)

echo [1/3] インスタンス "EcShop" を作成しています...
sqllocaldb info EcShop > nul 2>&1
if errorlevel 1 (
    sqllocaldb create EcShop -s
    if errorlevel 1 goto :failed
    echo       作成しました。
) else (
    echo       既に存在します。作成は省略します。
)

echo [2/3] インスタンスを開始しています...
sqllocaldb start EcShop > nul 2>&1
echo       起動しました。

echo [3/3] スキーマを適用しています...
where sqlcmd > nul 2>&1
if errorlevel 1 (
    echo       sqlcmd が見つからないため、SQL の直接適用は行いません。
    echo       start.cmd でアプリを起動すると、データベースは自動で作成されます。
) else (
    sqlcmd -S "(localdb)\EcShop" -E -C -Q "IF DB_ID('EcShopDb') IS NULL CREATE DATABASE EcShopDb" > nul
    if errorlevel 1 goto :failed
    sqlcmd -S "(localdb)\EcShop" -d EcShopDb -E -C -i "%~dp0db\01_schema.sql" > nul
    if errorlevel 1 goto :failed
    echo       EcShopDb にスキーマを適用しました。
)

echo.
echo ==========================================================
echo  準備が完了しました。start.cmd を実行してください。
echo ==========================================================
echo.
pause
exit /b 0

:failed
echo.
echo [エラー] 準備に失敗しました。上のメッセージを確認してください。
echo.
pause
exit /b 1
