# Mobilka

Учебные проекты на C# и .NET 10. Графические интерфейсы написаны на Avalonia с использованием MVVM. Для запуска на macOS нужен .NET 10 SDK.

**Автор** — Погудин Артём Алексеевич, группа 241-321.

## Карта с маршрутами и фигурами

Приложение отображает точки, линии и зоны из GeoJSON поверх карты OpenStreetMap. Оно умеет подбирать масштаб по загруженным объектам, сохранять состояние и экспортировать карту в PNG. [Ветка routemap](https://github.com/Catzomm/mobilka/tree/routemap)

Из корня репозитория запусти карту с демонстрационными маршрутами.

```bash
git switch routemap
dotnet run --project RouteMap/src/RouteMap.Desktop -- --demo
```

## Финансовый анализатор

Приложение импортирует операции из CSV и показывает статистику доходов и расходов. Главный экран поддерживает фильтры по месяцу и категории и поиск по операциям. [Ветка financial-analyzer](https://github.com/Catzomm/mobilka/tree/financial-analyzer)

Из корня репозитория запусти финансовый анализатор.

```bash
git switch financial-analyzer
dotnet run --project FinancialAnalyzer/FinancialAnalyzer.App
```
