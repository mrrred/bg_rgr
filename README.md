# Автопредприятие на Windows

Проекты используют .NET 8 и Windows Desktop 8. Для сборки файла решения `BD_RGR.slnx` на Windows используйте SDK с поддержкой формата SLNX, например .NET 10. API использует Npgsql 10.0.3. [Пакет Npgsql](https://www.nuget.org/packages/Npgsql/10.0.3)

WPF-клиент рассчитан на Windows 10 версии 2004 (сборка 19041) или новее. Для графиков и тепловых карт используется LiveCharts2. [Пакет LiveCharts2 для WPF](https://www.nuget.org/packages/LiveChartsCore.SkiaSharpView.WPF/2.0.5)

## Запуск

Команды приведены для PowerShell из корня `_rgz`. Создайте серверный файл конфигурации из шаблона, если его ещё нет.

```powershell
$localConfig = '.\BD_RGR\BD_RGR.Api\appsettings.Local.json'
if (-not (Test-Path -LiteralPath $localConfig)) {
    Copy-Item -LiteralPath .\info\config\appsettings.Local.example.json -Destination $localConfig
}
```

Заполните `Database.Host`, `Database.Port`, `Database.Name`, `Database.Accounts.Username` и `Database.Accounts.Password`. Для исходной настройки это `127.0.0.1`, `5432`, `mve` и `app_auth`. Для предметных запросов заполните `Username` и `Password` в `Database.BusinessRoles` для каждой используемой роли. API выбирает этот блок по роли из серверной сессии. Рабочие логины должны наследовать соответствующие группы PostgreSQL. Для кадровика и начальника гаражей используйте подключения hr_manager (u_hr_manager) и garage_chief (u_garage_chief). Серверный `appsettings.Local.json` исключён из Git и поставки.

Для готовых отчётов и аналитики используются рабочие логины из `Database.BusinessRoles`. Для ручного SELECT заполните `Database.Reporting.Username` и `Database.Reporting.Password` учётными данными PostgreSQL-логина с правами только на чтение, например `u_reader1`. Если подходящего логина ещё нет, скрипт `info/database/04_report_reader.sql` создаёт отдельный `u_report_reader`. После правок перезапустите API. В клиентском `clientsettings.json` задаётся адрес API.

Перед запуском этой версии выполните `info/database/05_role_menu.sql` в базе из `Database.Name` от владельца схемы `app` с правом выдавать доступ `app_auth`. Затем примените `info/database/06_staff_and_garage_chief_roles.sql` от администратора PostgreSQL и задайте пароли для двух новых рабочих логинов. Обновите их в серверном JSON. Примените также `info/database/07_garage_chief_employee_read.sql`, чтобы начальнику гаражей были доступны полные карточки сотрудников, города и улицы в режиме просмотра. Примените `info/database/08_garage_repair_permissions.sql`, чтобы инженер мог редактировать существующие ремонты и операции с узлами, а начальник гаражей мог просматривать ремонты. Затем примените `info/database/09_engineer_create_repairs.sql`, чтобы инженер также мог добавлять ремонты и операции с узлами. В приложении доступны шесть ролей. Учётные записи и привязки `app.users.id_role` сохраняются. Чтобы отозвать разрешение, обновите флаг в существующей строке. Новые права проверяются API при следующем запросе, а меню и кнопки WPF обновляются при следующем входе.

Из корня `_rgz` для базы `mve`:

```powershell
$psql = 'C:\Program Files\PostgreSQL\18\bin\psql.exe'
& $psql -X -h 127.0.0.1 -p 5432 -U postgres -d mve -v ON_ERROR_STOP=1 -f .\info\database\05_role_menu.sql
& $psql -X -h 127.0.0.1 -p 5432 -U postgres -d mve -v ON_ERROR_STOP=1 -f .\info\database\06_staff_and_garage_chief_roles.sql
& $psql -X -h 127.0.0.1 -p 5432 -U postgres -d mve -v ON_ERROR_STOP=1 -f .\info\database\07_garage_chief_employee_read.sql
& $psql -X -h 127.0.0.1 -p 5432 -U postgres -d mve -v ON_ERROR_STOP=1 -f .\info\database\08_garage_repair_permissions.sql
& $psql -X -h 127.0.0.1 -p 5432 -U postgres -d mve -v ON_ERROR_STOP=1 -f .\info\database\09_engineer_create_repairs.sql
```

После входа WPF загружает меню через `GET /menu`. При открытии пункта `BD_RGR.exe` загружает указанную библиотеку из комплекта приложения. Доступны модули `Tables`, `References`, `Documents`, `Analytics`, `Help` и `Settings`. `R/W/E/D` хранятся на уровне пары «роль и пункт меню». Запросы к предметным таблицам также ограничены правами PostgreSQL и RLS выбранного подключения. Старый API продолжает проверять права по прежней матрице ролей.

Сборка из терминала PowerShell в VS Code:

```powershell
dotnet build .\BD_RGR\BD_RGR.slnx
```

Чтобы собрать решение и запустить оба проекта одной командой, выполните скрипт. После закрытия WPF он остановит запущенный им API.

```powershell
.\BD_RGR\Start-Autopark.ps1
```

Для раздельного запуска откройте API в первом терминале.

```powershell
dotnet run --project .\BD_RGR\BD_RGR.Api\BD_RGR.Api.csproj
```

Во втором терминале запустите WPF. Файл `BD_RGR/BD_RGR/clientsettings.json` задаёт `http://127.0.0.1:5080`. Он копируется вместе с клиентом.

```powershell
dotnet run --project .\BD_RGR\BD_RGR\BD_RGR.csproj
```

На экране входа откройте «Регистрация», введите логин, пароль и выберите роль. После регистрации экран входа подставит логин. Смена пароля находится в «Разное → Сменить пароль». После успешной смены нужно войти снова.

Встроенная справка находится в «Справка → Руководство пользователя». Темы охватывают кнопки и формы каждого раздела, рабочие сценарии по ролям, настройки и разбор ошибок. Снимки WPF сделаны на демонстрационных записях на русском и английском языках.

## Документы и аналитика

- В «Документы» выберите шаблон или «Ручной SELECT». Доступный шаблон зависит от роли. Ручной редактор принимает один `SELECT` с необязательными `DISTINCT`, `JOIN`, `WHERE`, `GROUP BY`, `ORDER BY` и `LIMIT`. Для псевдонимов используйте `AS`. Разрешены `COUNT`, `SUM`, `AVG`, `MIN`, `MAX`, `LOWER`, `UPPER`. Источники ограничены таблицами маршрутов, пунктов, рейсов, грузоперевозок, истории пробега, гаражей, марок, моделей и транспорта, которые разрешены роли. Для диспетчеров паспорт автомобиля в готовых шаблонах фильтруется RLS. Доступ к ручному SELECT настраивается отдельным правом в матрице роли.

  ```sql
  SELECT id, name FROM public.model ORDER BY id LIMIT 20
  ```

- Ручной запрос выполняется через `POST /queries/select` в транзакции `READ ONLY`. Лимиты составляют 500 строк, 32 столбца и 4 секунды выполнения SQL. Готовые отчёты WPF собирает из ресурсов. CSV формируется локально из отображаемого результата с UTF‑8 BOM, локализованными заголовками и защитой текстовых ячеек от интерпретации как формул.
- «Аналитика» содержит девять дашбордов ЛР8 в пяти группах. Доступ зависит от роли. Графики, диаграммы и тепловая карта обновляются сразу после выбора фильтра. «Сбросить» возвращает исходные значения. Период включает обе даты и может охватывать несколько лет. Пока раздел открыт, WPF опрашивает API каждые 5 секунд. Кнопка «Экспорт» предлагает PNG и PDF. Для тепловой карты сохраняются видимые столбцы для всех грузовиков в выборке.
- «Разное → Настройки» сразу применяет тему, размер текста, язык, режим для дальтоников и плотность строк. Единый профиль `%LOCALAPPDATA%\BD_RGR\preferences.json` действует на экране входа и под любым аккаунтом приложения. При первом запуске новой версии из старого блока `Guest` переносятся язык, компактная плотность и крупный текст. Кнопка сброса возвращает светлую тему, обычный текст, русский язык и обычную плотность, а также выключает режим для дальтоников.

### Проверка этапа 6

Интеграционные сценарии выполнены на отдельной PostgreSQL 18.6, восстановленной из дампа. Для повторной проверки откройте готовый отчёт и ручной SELECT, выполните успешный запрос и запрос с ошибочным полем. Смените язык и выгрузите тот же результат. Проверьте заголовки и кириллицу в CSV. Откройте аналитику за период с рейсами, добавьте рейс из второй сессии и дождитесь изменения столбца без ручного обновления. Сохраните график в PNG и PDF и сверьте период в обоих файлах с экраном.

В проверке WPF изменение количества пассажиров после фиксации записи из второй сессии появлялось примерно через 4,7–4,9 секунды. Снимки отчёта и аналитики в справке получены из WPF на учебных данных.

## API ресурсов

WPF запрашивает таблицы, справочники и исходные данные готовых отчётов через `GET /tables/{resource}`. Секции аналитики загружаются через `GET /analytics/{dashboard}/{part}`. PostgreSQL вычисляет агрегаты, а WPF строит графики и тепловую карту. API проверяет роль и связывает значения фильтров параметрами Npgsql.

```http
GET /tables/trip?fields=date,route_id,passenger_count&filter=date:gte:2026-11-01&filter=date:lte:2026-11-30&filter=route_id:eq:1&sort=date&limit=100&offset=0&labels=false
```

- `fields` выбирает поля через запятую. `id` всегда входит в ответ. `labels=false` отключает вычисление подписей связей для чтения данных.
- Повторяющийся `filter=поле:операция:значение` объединяется через AND. Допустимы `eq`, `ne`, `gt`, `gte`, `lt`, `lte`, `contains` для текста, `in` для целых и ссылок, а также `null` и `notnull` без значения. Даты передаются в `yyyy-MM-dd`.
- `sort` и `desc` управляют сортировкой. `limit` ограничивает количество строк числом от 1 до 500, `offset` пропускает указанное количество строк. Без `limit` API возвращает все подходящие строки после заданного смещения. WPF отправляет `limit=50` и вычисляет `offset` для обычных таблиц. Аналитика читает данные без пагинации. `afterId` позволяет читать строки после указанного ID при возрастающей сортировке по ID и нулевом смещении.
- `latestBy=vehicle_id&sort=reading_date&desc=true` выбирает по одной исходной строке на машину из журнала пробега. Рейтинг пробега загружается из отдельной секции `GET /analytics/mileage/ranking`, где SQL рассчитывает разность показаний.
- `GET /tables` сообщает редактируемые поля и `queryFields`. Например, `vehicle_id` у подтипа доступен для чтения и фильтрации.

Примеры аналитики и файлы запросов перечислены в [руководстве по дашбордам](../info/DASHBOARDS_GUIDE.md).

## Проверка PostgreSQL

Если в `mve` уже есть `app.users` и `app.roles`, а предметная схема `public` пуста, загрузите структуру от администратора PostgreSQL. Дамп содержит структуру, права и RLS. Таблицы `app` сохраняются. Для заполненной базы сначала сверьте её схему с дампом.

```powershell
& 'C:\Program Files\PostgreSQL\18\bin\psql.exe' -X -h 127.0.0.1 -p 5432 -U postgres -d mve --single-transaction -v ON_ERROR_STOP=1 -f .\info\database\mve_schema.sql
```

Запустите `info/database/03_check_app_auth.sql` под служебным логином. `psql` запросит пароль, если он требуется.

```powershell
psql -X -h 127.0.0.1 -p 5432 -d mve -U app_auth -v ON_ERROR_STOP=1 -f .\info\database\03_check_app_auth.sql
```

Скрипт показывает поля, индекс на `lower(username)`, пять ролей и действующие привилегии. Если нужных прав не хватает, владелец базы может применить только недостающие из следующих выдач. Для тестовой базы замените `mve` на её имя.

```sql
GRANT CONNECT ON DATABASE mve TO app_auth;
GRANT USAGE ON SCHEMA app TO app_auth;
GRANT SELECT (id, code) ON app.roles TO app_auth;
GRANT SELECT (id, username, password_hash, id_role),
      INSERT (username, password_hash, id_role),
      UPDATE (password_hash) ON app.users TO app_auth;
GRANT USAGE ON SEQUENCE app.users_id_seq TO app_auth;
```

Для отдельной тестовой базы сначала выполните `01_create_app_accounts.sql` и `02_seed_app_roles.sql` из `info/database` от владельца тестовой базы. Создайте отдельный служебный логин для тестов и выдайте ему указанные права.

## Учебная копия и ручная проверка

Запустите отдельный экземпляр PostgreSQL 18 на loopback. Следующие команды используют новый каталог и тестовый порт `55497`. При инициализации задайте тестовый пароль для `postgres`.

```powershell
$pgBin = 'C:\Program Files\PostgreSQL\18\bin'
$testCluster = Join-Path $env:TEMP ('autopark-' + [guid]::NewGuid().ToString('N'))
& "$pgBin\initdb.exe" -D $testCluster -U postgres --auth=scram-sha-256 --pwprompt --encoding=UTF8
& "$pgBin\pg_ctl.exe" start -D $testCluster -l (Join-Path $testCluster 'server.log') -o '-h 127.0.0.1 -p 55497' -w
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d postgres
```

В открывшемся `psql` создайте базу `mve_stage3` и роли из дампа. После SQL задайте тестовые пароли для `app_auth` и четырёх рабочих логинов и `u_reader1` командой `\password имя_логина`, затем выйдите через `\q`.

```sql
CREATE ROLE mrred;
CREATE ROLE director_role;
CREATE ROLE pass_dispatcher_role;
CREATE ROLE cargo_dispatcher_role;
CREATE ROLE garage_engineer_role;
CREATE ROLE read_only_role;
CREATE ROLE u_director LOGIN IN ROLE director_role;
CREATE ROLE u_pass_dispatcher LOGIN IN ROLE pass_dispatcher_role;
CREATE ROLE u_cargo_dispatcher LOGIN IN ROLE cargo_dispatcher_role;
CREATE ROLE u_engineer LOGIN IN ROLE garage_engineer_role;
CREATE ROLE u_reader1 LOGIN IN ROLE read_only_role;
CREATE ROLE app_auth LOGIN;
CREATE DATABASE mve_stage3;
```

Если тестовый сервер слушает `55497`, восстановите схемы из корня `_rgz`.

```powershell
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\mve_schema.sql
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\01_create_app_accounts.sql
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\02_seed_app_roles.sql
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\05_role_menu.sql
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\06_staff_and_garage_chief_roles.sql
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\07_garage_chief_employee_read.sql
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\08_garage_repair_permissions.sql
& "$pgBin\psql.exe" -X -h 127.0.0.1 -p 55497 -U postgres -d mve_stage3 -v ON_ERROR_STOP=1 -f .\info\database\09_engineer_create_repairs.sql
```

Выполните выдачи прав `app_auth` из предыдущего раздела в `mve_stage3`. Укажите эту базу, порт и тестовые учётные данные в серверном JSON, затем запустите `Start-Autopark.ps1`.

1. Зарегистрируйте директора, обоих диспетчеров и инженера. Под директором создайте город, улицу, сотрудника и начните создавать бригаду. Попробуйте сохранить форму с пустым полем «Бригадир» и проверьте сообщение об обязательном поле. Найдите сотрудника по ФИО, назначьте бригадиром и сохраните. Откройте карточку по ФИО в таблице и вернитесь. Проверьте, что строка, поиск и сортировка восстановились.
2. Под директором создайте марку, модель и гараж. Под каждым диспетчером создайте машину своего типа. Под пассажирским добавьте два пункта, маршрут, закрепление и рейс. Под грузовым создайте груз с типом, выбранным из справочника, и перевозку. Откройте позиции груза из карточки перевозки. Для создания типа груза используйте директора.
3. Под директором откройте карточку сотрудника и раздельно проверьте кадровую запись, членство в бригаде и закрепление за машиной. Если нужны кадровые справочники, заполните их в меню «Справочники». Добавьте ремонт и проверьте статус транспорта в его карточке. После удаления последнего активного ремонта статус должен стать «Исправен».
4. Под инженером в «История пробега» добавьте показания 100 и 185 км на две разные даты для одной машины. Проверьте, что обе строки появились в таблице. Повторите показание на одну из дат и проверьте сообщение о дубликате.

5. Зарегистрируйте кадровика и начальника гаражей. Под кадровиком создайте сотрудника и кадровую запись. Под начальником гаражей найдите сотрудника по ФИО, назначьте его бригадиром и откройте карточку по ссылке. В карточке должны быть видны все поля, в том числе названия города и улицы. Проверьте, что карточку и оба справочника можно открыть только для просмотра. Под инженером добавьте ремонт и операцию с узлом, затем измените операцию и закройте ремонт. Под начальником гаражей откройте ремонт в режиме просмотра.

После проверки остановите учебный экземпляр командой `& "$pgBin\pg_ctl.exe" stop -D $testCluster -m fast -w`.

Для проверки исторических записей транспорта выполните под директором запрос. Он показывает автомобили без подтипа и автомобили с несколькими подтипами.

```sql
SELECT v.id, v.registration_number
FROM public.vehicle v
LEFT JOIN public.passenger_vehicle p ON p.vehicle_id = v.id
LEFT JOIN public.truck t ON t.vehicle_id = v.id
LEFT JOIN public.auxiliary_vehicle a ON a.vehicle_id = v.id
WHERE (p.id IS NOT NULL)::int + (t.id IS NOT NULL)::int + (a.id IS NOT NULL)::int <> 1;
```
