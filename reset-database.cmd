@echo off
setlocal
chcp 932 > nul
title EC Web Shop - データベースの初期化

echo ==========================================================
echo  EC Web Shop  データベースを初期状態に戻します
echo ==========================================================
echo.
echo  EcShopDb を削除して作り直します。
echo  登録した商品・注文・会員はすべて失われます。
echo.
set /p ANSWER="本当に初期化しますか？ (Y/N) : "
if /i not "%ANSWER%"=="Y" (
    echo 中止しました。
    pause
    exit /b 0
)

sqllocaldb start EcShop > nul 2>&1
sqlcmd -S "(localdb)\EcShop" -E -C -Q "IF DB_ID('EcShopDb') IS NOT NULL BEGIN ALTER DATABASE EcShopDb SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE EcShopDb; END"
if errorlevel 1 (
    echo [エラー] 削除に失敗しました。アプリが起動中の場合は先に終了してください。
    pause
    exit /b 1
)

echo.
echo データベースを削除しました。
echo start.cmd を実行すると、スキーマと初期データが自動で作り直されます。
echo.
pause
