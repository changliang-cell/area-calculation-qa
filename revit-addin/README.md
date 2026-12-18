# AreaCalculationQA — Revit 2024 / 2025 / 2026 / 2027 原生建照面積與圖面建置外掛

免 AI、免 MCP、免安裝 Node.js！透過 `revit-addin\dist\install-revit-addin.cmd` 即可於同事電腦部署獨立的功能區頁籤 **`建照面積 QA`**。

---

## 一、免編譯快速安裝

1. 先關閉執行中的 Autodesk Revit。
2. 雙擊執行 **`revit-addin\dist\install-revit-addin.cmd`**（自動偵測 Revit 2024 / 2025 / 2026 / 2027）。
3. 重開 Revit 點選 **`建照面積 QA`** 頁籤。

---

## 二、自行編譯與離線單元測試

注意：若要編譯全數 4 個版本（含 Revit 2027 `net10.0-windows`），請使用具備 .NET 10 SDK 的 `dotnet.exe`；僅編譯 2024–2026 時 .NET 8 SDK 即可。

```powershell
$dotnet = "C:\Users\hank8\AppData\Local\Microsoft\dotnet\dotnet.exe"
& $dotnet build revit-addin/src/AreaCalculationQA.csproj -c Release.R24
& $dotnet build revit-addin/src/AreaCalculationQA.csproj -c Release.R25
& $dotnet build revit-addin/src/AreaCalculationQA.csproj -c Release.R26
& $dotnet build revit-addin/src/AreaCalculationQA.csproj -c Release.R27
& $dotnet run --project revit-addin/tests/AreaCalculationQA.Tests/AreaCalculationQA.Tests.csproj
```
