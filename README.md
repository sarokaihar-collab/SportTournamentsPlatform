# SportsTournamentPlatform

Учебный backend-проект платформы для организации футбольных турниров. Основной фокус проекта — проектирование и реализация серверной части на современном .NET: бизнес-логика, работа с несколькими хранилищами данных, межсервисное взаимодействие, фоновые процессы, real-time коммуникации, тестирование и эксплуатационные аспекты.

> **Статус архитектуры на 23 декабря 2026:** gRPC-взаимодействие ChatService → Main API для проверки существования турнира реализовано. Keycloak подключён к Main API: JWT Bearer, локальная identity mapping и создание пользователя при первом входе проверены вручную через Postman и автоматизированными тестами. Полная аутентификация ChatService, авторизация членства в турнире и service-to-service authentication ещё не реализованы.

## Содержание

- [Полный архитектурный документ](docs/ARCHITECTURE.md) — принятые решения, ограничения, security boundaries, технический долг и roadmap.
- [Цели и область проекта](#цели-и-область-проекта)
- [Технологический стек](#технологический-стек)
- [Структура solution](#структура-solution)
- [Архитектура приложения](#архитектура-приложения)
- [Аутентификация и локальная identity Main API](#аутентификация-и-локальная-identity-main-api)
- [Схема взаимодействия компонентов](#схема-взаимодействия-компонентов)
- [Ключевые архитектурные решения и trade-offs](#ключевые-архитектурные-решения-и-trade-offs)
- [Владение данными и границы сервисов](#владение-данными-и-границы-сервисов)
- [Надёжность и обработка ошибок](#надёжность-и-обработка-ошибок)
- [Безопасность и известные ограничения](#безопасность-и-известные-ограничения)
- [Локальная инфраструктура](#локальная-инфраструктура)
- [Сборка и тестирование](#сборка-и-тестирование)
- [Текущий статус и дальнейшее развитие](#текущий-статус-и-дальнейшее-развитие)

## Цели и область проекта

Платформа предназначена для создания и управления футбольными турнирами. В предметной области присутствуют турниры, организаторы, команды, игроки, регистрация и дальнейшие турнирные операции. Отдельно развивается чат турнира.

Проект используется для практического изучения backend-разработки на C#/.NET. Приоритет — корректные границы ответственности, бизнес-инварианты, работа с данными, устойчивость к сбоям и проверяемость кода. UI и DevOps не являются основным фокусом текущего этапа.

Текущий MVP чата предусматривает **один общий чат на турнир**. Личные сообщения, отдельные командные чаты, треды, реакции и вложения в текущий scope не входят.

## Технологический стек

| Область | Технологии | Назначение |
|---|---|---|
| Backend | C#, .NET 10, ASP.NET Core | HTTP API и отдельные backend-сервисы |
| Реляционные данные | PostgreSQL, EF Core | Основные бизнес-данные платформы и данные NotificationService |
| Документные данные | MongoDB | История сообщений ChatService |
| Кэширование | Redis, `IDistributedCache` | Распределённый кэш для данных, которые допустимо повторно получить из источника |
| Асинхронное взаимодействие | RabbitMQ, MassTransit | Доставка интеграционных событий между сервисами |
| Real-time | SignalR | Доставка сообщений чата подключённым клиентам |
| Identity / access management | Keycloak, OpenID Connect, OAuth 2.0, JWT Bearer | Аутентификация пользователей Main API и выдача токенов |
| Внутренний RPC | gRPC / Protocol Buffers | Реализованный синхронный вызов ChatService → Main API для проверки существования турнира; проверка пользовательских прав ещё впереди |
| Тестирование | xUnit, ASP.NET Core TestServer и тестовые инфраструктурные компоненты | Unit и integration tests |
| Контейнеризация | Docker Compose | Локальный запуск инфраструктурных зависимостей |

## Структура solution

Solution разделён на следующие проекты:

| Проект | Ответственность |
|---|---|
| `SportTournaments.Api` | Основной ASP.NET Core API: HTTP endpoints, composition root и подключение Application/Infrastructure |
| `SportTournaments.Application` | Use cases, команды, обработчики, запросы и интерфейсы доступа к данным/внешним зависимостям |
| `SportTournaments.Domain` | Доменная модель, бизнес-инварианты и правила предметной области |
| `SportTournaments.Infrastructure` | Реализации инфраструктурных интерфейсов: EF Core, PostgreSQL, Redis, Outbox и интеграции |
| `SportTournaments.Contracts` | Общие транспортные контракты, включая gRPC `.proto` для взаимодействия ChatService и Main API |
| `SportTournaments.ChatService` | Отдельный ASP.NET Core сервис чата: SignalR Hub, HTTP API истории и MongoDB persistence |
| `SportTournaments.ChatClient` | Консольный клиент для ручной проверки SignalR, переподключения и синхронизации истории; не production UI |
| `SportTournaments.NotificationService` | Отдельный сервис обработки уведомлений и интеграционных событий |
| `SportTournaments.UnitTests` | Unit tests для Domain, Application и других изолируемых компонентов |
| `SportTournaments.IntegrationTests` | Проверка взаимодействия API, Infrastructure и тестовых хранилищ/интеграций |

### Зависимости основных слоёв

Базовое направление зависимостей основного приложения:

- `Application` → `Domain`.
- `Infrastructure` → `Application` и `Domain`.
- `Api` → `Application` и `Infrastructure`.
- `UnitTests` → тестируемые проекты, прежде всего `Domain` и `Application`.
- `IntegrationTests` → API и необходимые инфраструктурные/test dependencies.

Контроллеры API не должны содержать бизнес-логику или напрямую управлять `DbContext`. Они принимают запрос, вызывают Application use case/query и формируют HTTP-ответ.

`ChatService` — отдельный сервис и не использует напрямую `SportTournaments.Domain`, `Application` или `Infrastructure` основного приложения. Межсервисное взаимодействие выполняется через сетевые контракты, а не через общую базу данных или общие внутренние классы.

## Архитектура приложения

### Main API

Main API — владелец основной бизнес-логики платформы. Он предоставляет внешние HTTP endpoints и использует Application для выполнения операций.

Ключевые обязанности:

- создание турниров и получение данных о турнирах;
- управление жизненным циклом турнира и регистрацией;
- применение доменных правил;
- взаимодействие с PostgreSQL через Infrastructure;
- использование Redis для кэширования там, где это оправдано;
- публикация интеграционных событий через Outbox и RabbitMQ.

В текущей реализации среди основных сценариев есть создание турнира, получение списка/деталей и открытие регистрации. Main API также выступает gRPC server для внутренних запросов ChatService и владеет локальными пользовательскими сущностями `User` и `UserIdentity`. Аутентификация HTTP-запросов выполняется через Keycloak JWT Bearer; локальный `User.Id` используется в бизнес-модели.

### Аутентификация и локальная identity Main API

Main API использует Keycloak Realm `sports-tournament` как доверенный OpenID Provider. JWT Bearer настроен с `Authority = http://localhost:8080/realms/sports-tournament` и `Audience = sports-tournament-api` для локального Development; HTTPS обязателен вне Development. Web client `sports-tournament-web` получает user access token через Authorization Code Flow + PKCE, а audience mapper добавляет API client в `aud`.

В PostgreSQL локальный `User` отделён от внешней учётной записи Keycloak. `UserIdentity` связывает внутренний `User.Id` с `(Issuer, Subject)` из проверенной identity. При первом аутентифицированном запросе `KeycloakCurrentUserService` создаёт обе записи; дальнейшие запросы используют внутренний ID. Уникальный индекс `(Issuer, Subject)` защищает от дублирования при конкурентном первом входе.

Это реализует аутентификацию и локальную идентификацию для Main API, но не заменяет авторизацию на уровне конкретного турнира. Решение о доступе к турниру должно учитывать бизнес-связи и роли в Main API.

### Domain и Application

`Domain` содержит модель предметной области и инварианты. Например, сущность Tournament проверяет допустимость значений при создании и запрещает недопустимые переходы состояния.

`Application` описывает сценарии использования системы: команды, handlers, queries и интерфейсы, через которые сценарии обращаются к хранилищам и другим зависимостям. Это позволяет не привязывать бизнес-сценарии к конкретному провайдеру БД или транспортному протоколу.

### Infrastructure

`Infrastructure` реализует технические детали, необходимые основному приложению:

- доступ к PostgreSQL через EF Core;
- конфигурации EF Core и миграции;
- распределённое кэширование через Redis;
- Outbox persistence и фоновую публикацию сообщений в RabbitMQ;
- адаптеры для внешних технических зависимостей.

### ChatService

ChatService — самостоятельный backend-сервис для общения участников внутри турнира.

Его обязанности:

- принимать real-time подключения через SignalR;
- управлять группами вида `tournament:{tournamentId}`;
- валидировать и сохранять сообщения в MongoDB;
- рассылать сохранённые сообщения подключённым участникам группы;
- предоставлять HTTP API для постраничного чтения истории;
- поддерживать восстановление пропущенных сообщений после переподключения клиента.

При отправке сообщения текущая последовательность — **сначала запись в MongoDB, затем broadcast через SignalR**. История остаётся доступной через HTTP API, даже если клиент был отключён во время broadcast.

Для истории используется cursor-based pagination. Курсор составной: `SentAtUtc` + MongoDB `ObjectId`. Это позволяет однозначно упорядочивать сообщения даже при совпадающем времени отправки. Для истории и для выборки сообщений после курсора используются соответствующие варианты сортировки и фильтрации.

### NotificationService

NotificationService — отдельный потребитель асинхронных интеграционных событий. Main API публикует события через Outbox в RabbitMQ; NotificationService обрабатывает их независимо от HTTP-запроса, выполняя задачи уведомления и сохраняя собственные записи доставки.

Такой подход не требует, чтобы Main API синхронно ожидал завершения отправки уведомления.

## Схема взаимодействия компонентов

На схеме сплошные связи обозначают реализованные механизмы взаимодействия. gRPC между ChatService и Main API уже используется для проверки существования турнира. Проверка membership/permissions пользователя и защита service-to-service канала остаются следующими задачами безопасности.

```mermaid
flowchart LR
    WebClient["Будущий React Web Client"]
    ChatClient["ChatClient\nConsole / manual test"]

    subgraph Main["Main API process"]
        Api["ASP.NET Core REST API"]
        App["Application"]
        Domain["Domain"]
        Infra["Infrastructure"]
        Outbox["Outbox publisher"]
        Api --> App
        App --> Domain
        Infra --> App
        Infra --> Domain
        Infra --> Outbox
    end

    subgraph Chat["ChatService process"]
        Hub["SignalR ChatHub"]
        History["HTTP Chat Messages API"]
        ChatPersistence["MongoDB repository"]
        Hub --> ChatPersistence
        History --> ChatPersistence
    end

    subgraph Notifications["NotificationService process"]
        Consumer["RabbitMQ consumer"]
        Delivery["Notification persistence / delivery"]
        Consumer --> Delivery
    end

    PostgreSQL[("PostgreSQL")]
    Redis[("Redis")]
    MongoDB[("MongoDB")]
    RabbitMQ[("RabbitMQ")]
    Keycloak["Keycloak Realm: sports-tournament"]

    WebClient -->|"OIDC Authorization Code + PKCE"| Keycloak
    WebClient -->|"REST + Bearer access token"| Api
    Api <-->|"OIDC discovery / JWKS"| Keycloak
    WebClient -->|"SignalR"| Hub
    ChatClient -->|"SignalR"| Hub
    ChatClient -->|"HTTP history / sync"| History

    Infra --> PostgreSQL
    Infra --> Redis
    Outbox -->|"publish integration events"| RabbitMQ
    RabbitMQ --> Consumer
    ChatPersistence --> MongoDB

    Chat -->|"gRPC: CheckTournamentExists (implemented)"| Api
```

### Типы взаимодействия и когда они используются

| Механизм | Модель взаимодействия | Пример в проекте |
|---|---|---|
| REST / HTTP + JSON | Синхронный request/response, удобный для внешних клиентов | Web Client → Main API; ChatClient → ChatService history API |
| gRPC + Protobuf | Реализованный синхронный типизированный RPC между backend-сервисами | ChatService → Main API: `CheckTournamentExists`; далее контракт будет расширен проверкой доступа пользователя |
| RabbitMQ + MassTransit | Асинхронная доставка сообщений и событий | Main API → NotificationService |
| SignalR | Двустороннее real-time соединение с клиентами | ChatService → участники группы турнира |

Эти механизмы решают разные задачи и не должны заменять друг друга без конкретной причины.

## Ключевые архитектурные решения и trade-offs

### 1. Слоистая архитектура и Dependency Inversion

**Решение:** разделить Domain, Application, Infrastructure и API.

**Плюсы:** бизнес-правила не привязаны к EF Core, PostgreSQL или ASP.NET Core; use cases проще тестировать; технические реализации можно менять за интерфейсами.

**Цена:** больше проектов, файлов и явных контрактов; для очень простой операции слоистая структура может выглядеть многословной. Новые абстракции добавляются только при наличии реальной границы ответственности, а не ради количества интерфейсов.

### 2. Отдельный ChatService

**Решение:** чат вынесен из Main API в самостоятельный сервис.

**Плюсы:** real-time соединения и хранение сообщений развиваются независимо от домена турниров; отдельный масштабируемый процесс для WebSocket/SignalR нагрузки; собственная модель хранения.

**Цена:** сетевые вызовы, отдельная конфигурация и deployment, усложнение локальной разработки, необходимость учитывать отказ Main API и межсервисную авторизацию.

### 3. PostgreSQL для бизнес-данных и MongoDB для сообщений

**Решение:** PostgreSQL остаётся основным хранилищем турниров и реляционных бизнес-связей; MongoDB хранит документы сообщений.

**Плюсы:** каждое хранилище соответствует характеру своих данных; чат не требует включать историю сообщений в реляционную модель основного приложения.

**Цена:** две СУБД означают отдельное обслуживание, резервное копирование, мониторинг и согласование данных. Нельзя рассчитывать на общую ACID-транзакцию между PostgreSQL и MongoDB.

### 4. Отдельное владение данными сервисами

**Решение:** ChatService обращается к данным чата через собственный репозиторий и MongoDB; Main API остаётся владельцем турниров и связанной бизнес-модели.

**Плюсы:** сервисы не разделяют `DbContext`, таблицы и внутренние domain entities; внутренние изменения одного сервиса меньше затрагивают другой.

**Цена:** для получения чужих бизнес-данных требуется сетевой контракт. Вызов удалённого сервиса добавляет latency и зависимость от его доступности.

### 5. REST для внешних клиентов, gRPC для внутренних синхронных вызовов

**Решение:** сохранить REST API как внешний контракт; использовать gRPC/Protobuf для типизированного backend-to-backend RPC.

**Плюсы gRPC:** строгий контракт, генерация клиентского/серверного кода, бинарная сериализация, HTTP/2 и поддержка streaming.

**Цена:** дополнительные `.proto`-контракты и генерация, необходимость согласовывать совместимость, более требовательная настройка HTTP/2/TLS и менее простая ручная отладка.

**Статус:** контракт `TournamentService.CheckTournamentExists` реализован в Contracts, серверная реализация — в Main API, typed client и adapter — в ChatService. Текущий контракт подтверждает только существование турнира; он не подтверждает права конкретного пользователя.

### 6. RabbitMQ для асинхронных интеграционных событий

**Решение:** использовать брокер, когда вызывающему сервису не требуется немедленный результат обработки.

**Плюсы:** временная независимость сервисов, буферизация нагрузки, возможность повторной обработки и масштабирования consumers.

**Цена:** eventual consistency, необходимость идемпотентности consumer, retry/dead-letter политики, наблюдаемость очередей и версионирование событий.

### 7. Outbox Pattern

**Решение:** интеграционное событие сначала записывается в Outbox в транзакции с бизнес-изменением, а фоновый publisher доставляет его в RabbitMQ.

**Плюсы:** уменьшает риск ситуации, когда бизнес-данные сохранились, а публикация события потерялась из-за сбоя между записью в БД и отправкой в брокер.

**Цена:** дополнительная таблица/хранилище, фоновый процесс, обработка повторной публикации и необходимость идемпотентных consumers. Outbox не означает exactly-once delivery.

### 8. Redis как кэш, а не источник истины

**Решение:** использовать Redis для ускорения повторного чтения, оставляя основное состояние в PostgreSQL или соответствующем сервисе-владельце.

**Плюсы:** снижение количества повторных обращений к основной БД и возможность распределённого кэша между экземплярами API.

**Цена:** инвалидация, TTL, риск устаревших значений, дополнительные сетевые зависимости. Кэшируемые данные должны быть восстанавливаемыми из источника истины.

### 9. SignalR для real-time, HTTP API для истории

**Решение:** SignalR используется для доставки новых сообщений онлайн, а HTTP API — для получения сохранённой истории и синхронизации после reconnect.

**Плюсы:** realtime-доставка не смешивается с долговременным хранением; отключённый клиент может восстановить пропущенные сообщения из MongoDB.

**Цена:** клиенту нужно управлять курсором, повторной синхронизацией, дедупликацией и ошибками обоих каналов доставки. SignalR сам по себе не является надёжным хранилищем истории.

### 10. Cursor-based pagination

**Решение:** вместо offset pagination использовать составной курсор по времени сообщения и `ObjectId`.

**Плюсы:** стабильное перемещение по истории и отсутствие необходимости пропускать большое число записей через `Skip`; второй ключ разрешает совпадения timestamp.

**Цена:** клиент должен корректно хранить и передавать оба значения курсора; запрос и индекс должны использовать согласованные поля и порядок сортировки.

### 11. Persistence before broadcast

**Решение:** ChatHub сначала сохраняет сообщение в MongoDB, затем рассылает его через SignalR.

**Плюсы:** успешно сохранённая история остаётся доступной даже если realtime-доставка не удалась.

**Цена:** отправитель может столкнуться с неопределённым результатом, если запись прошла, а соединение оборвалось до подтверждения. Для безопасных автоматических повторов в будущем потребуется idempotency key.

### 12. Раздельные стратегии concurrency

**Решение:** конкурентный доступ защищается на уровне конкретной операции подходящим механизмом — ограничениями БД, транзакциями, optimistic concurrency или блокировками при необходимости.

**Плюсы:** нет глобального применения одного механизма ко всем сущностям без анализа требований.

**Цена:** для каждой операции нужно явно определить инварианты и сценарии конкурентного изменения.

## Владение данными и границы сервисов

| Данные | Владелец | Хранилище | Комментарий |
|---|---|---|---|
| Турниры и их бизнес-состояние | Main API | PostgreSQL | Source of truth для турниров |
| Пользователи и бизнес-связи | Main API | PostgreSQL | Внутренние идентификаторы и отношения платформы |
| История сообщений турнира | ChatService | MongoDB | Документы сообщений и cursor pagination |
| Данные доставки уведомлений | NotificationService | PostgreSQL | Собственные записи сервиса уведомлений |
| Кэшируемые значения | Сервис, владеющий исходными данными | Redis | Производные/временные данные, не источник истины |
| Интеграционные события | Публикующий сервис / broker contract | Outbox + RabbitMQ | Контракты должны быть версионируемыми |

Сервисы не должны напрямую читать или изменять таблицы базы данных другого сервиса. Для синхронного запроса используется API-контракт (внутренний gRPC уже применяется для проверки существования турнира), для асинхронного обмена — интеграционные события через брокер.

## Надёжность и обработка ошибок

- Сетевой вызов другого сервиса рассматривается как потенциально медленный и ненадёжный: нужны timeout/deadline, cancellation и осмысленная обработка недоступности зависимости.
- Повторять можно только операции, безопасные для повтора, либо операции с механизмом идемпотентности. Повторная отправка сообщения без idempotency key может создать дубликат.
- RabbitMQ consumers должны учитывать повторную доставку сообщения. Outbox publisher также может публиковать событие повторно.
- В чате MongoDB хранит историю; SignalR обеспечивает online-доставку. После reconnect клиент повторно вступает в группу и синхронизирует историю через HTTP endpoint.
- Дедупликация в текущем ChatClient ограничена окном последних 10 000 ID и живёт в памяти процесса. Это не является долговременной exactly-once гарантией.
- Курсор синхронизации текущего консольного клиента также хранится в памяти. После полного перезапуска клиента синхронизация начинается с начала истории, пока не будет добавлено долговременное хранение пользовательской позиции.
- Следует логировать корреляционные идентификаторы, ошибки межсервисных вызовов, retry и результаты фоновой обработки, не записывая секреты и чувствительные данные.

## Безопасность и известные ограничения

### Main API — аутентификация реализована

- Keycloak 26.8.1 запущен локально в Docker и использует отдельную PostgreSQL database `keycloak` и отдельную роль `keycloak_user`.
- Realm: `sports-tournament`.
- Backend/resource audience: `sports-tournament-api`.
- Browser/Postman OIDC client: `sports-tournament-web` (Public Client, Standard Flow, PKCE required).
- Client Scope `sports-tournament-api-audience` с Audience mapper подключён к web client как Default.
- Main API использует JwtBearer с Authority Realm и Audience `sports-tournament-api`; local Development разрешает HTTP metadata, production configuration должна требовать HTTPS.
- `UserIdentity` связывает `(Issuer, Subject)` Keycloak с локальным `User.Id`; первый вход создаёт локальные записи.
- Unit tests, PostgreSQL concurrency integration test и ручной POST через Postman подтвердили основной сценарий.

### ChatService и авторизация — ещё не завершены

- ChatService пока не настроен на проверку JWT от Keycloak; в ChatHub всё ещё используется фиксированный development sender identity.
- Проверка существования турнира через gRPC не доказывает, что пользователь является участником турнира или имеет право читать/отправлять сообщения.
- Нужно защищать `JoinTournament`, HTTP history/read и `SendMessage`; SignalR group — механизм маршрутизации, а не authorization boundary.
- Нужно расширить gRPC контракт для проверки user-to-tournament access и защитить gRPC service-to-service authentication (service identity/credentials или mTLS).
- Нужно определить передачу access token в SignalR WebSocket (query `access_token` должна обрабатываться только для hub path, а не глобально для всех endpoint).
- Нельзя доверять `UserId`, который клиент присылает в body/query/message payload; identity извлекается на сервере из проверенного principal.

### Общие требования

- Не объединять внешние учётные записи только по совпадению Email; основной внешний ключ — `(Issuer, Subject)`.
- Не отправлять ID Token в API вместо Access Token.
- Не отключать проверку JWT signature, issuer, audience или expiration ради локального прохождения запроса.
- Не помещать пароли, client secrets, connection strings и токены в Git, логи, README или handoff.
- Не возвращать клиентам внутренние exception messages, stack traces или connection strings.
- Перед production необходимы HTTPS, безопасное управление секретами, авторизация по ресурсам, service-to-service authentication, rate limiting, аудит важных действий, health checks, observability и backup/restore.

## Локальная инфраструктура

Для локальной разработки используются Docker Compose и следующие известные host-порты:

| Компонент | Host endpoint | Назначение |
|---|---|---|
| PostgreSQL | `127.0.0.1:5433` | Основная БД платформы |
| Redis | `127.0.0.1:6379` | Distributed cache |
| RabbitMQ | `127.0.0.1:5672` | AMQP endpoint |
| RabbitMQ Management UI | `http://localhost:15672` | Управление и просмотр очередей |
| MongoDB | `127.0.0.1:27017` | База ChatService |
| Keycloak | `127.0.0.1:8080` | OIDC provider для локальной аутентификации Main API |

Основные известные имена баз данных: `sports_tournament` для основной платформы, `sports_tournament_chat` для чата, `sport_tournaments_notification_service` для NotificationService и `keycloak` для Keycloak. Для IntegrationTests используется отдельная `sports_tournament_integration_tests`.

Фактические настройки подключения и переменные окружения следует проверять в `docker-compose.yml`, `.env`, `appsettings*.json` и User Secrets соответствующего проекта. Не добавляйте реальные пароли в README или другие файлы репозитория.

Compose project name используется как `sportstournamentplatform`; его следует сохранять при локальном запуске, чтобы избежать конфликтов имён контейнеров.

## Сборка и тестирование

Из корня репозитория:

```powershell
# Restore dependencies
dotnet restore .\SportTournamentsPlatform.sln

# Build solution
dotnet build .\SportTournamentsPlatform.sln

# Release build
dotnet build .\SportTournamentsPlatform.sln --configuration Release

# Unit tests
dotnet test .\tests\SportTournaments.UnitTests\SportTournaments.UnitTests.csproj

# Integration tests
dotnet test .\tests\SportTournaments.IntegrationTests\SportTournaments.IntegrationTests.csproj
```

Для ChatService и MongoDB могут понадобиться запущенные локальные инфраструктурные зависимости и настроенные User Secrets. IntegrationTests могут требовать тестовую PostgreSQL и другие зависимости, определённые конфигурацией конкретного test fixture.

В репозитории настроен GitHub Actions workflow для restore, Release build и Unit Tests. Успешный CI не заменяет локальную проверку IntegrationTests, если они не включены в workflow.

## Текущий статус и дальнейшее развитие

### Реализовано или проверено

- Основной API и разделение Domain / Application / Infrastructure.
- PostgreSQL и EF Core для основных бизнес-данных; Redis как distributed cache.
- Outbox и асинхронная интеграция с RabbitMQ / NotificationService.
- Отдельный ChatService с MongoDB persistence, SignalR и HTTP API для cursor-based истории.
- SignalR automatic reconnect, повторное вступление в группу и синхронизация пропущенных сообщений в ChatClient.
- gRPC контракт `TournamentService.CheckTournamentExists`, Main API gRPC server и ChatService typed client/adapter.
- `TournamentChatAccessService` и проверки существования турнира из ChatHub.
- Keycloak 26.8.1, Realm `sports-tournament`, clients `sports-tournament-api` и `sports-tournament-web`, audience mapper.
- Main API JWT Bearer validation с Authority/Audience от Keycloak.
- `User` и `UserIdentity`, уникальные индексы, `KeycloakCurrentUserService` и создание локальной identity при первом входе.
- Unit tests для CurrentUserService и Integration Test конкурентного `GetOrCreateByExternalIdentityAsync` на двух независимых PostgreSQL DbContext.
- Ручная проверка через Postman: GET API с access token возвращает 200; POST создаёт турнир и записи в `users` и `user_identities`.
- Пользователь подтвердил полный зелёный прогон UnitTests и IntegrationTests на 23 декабря 2026.

### Согласованная дорожная карта

#### Этап 1. Безопасность и идентификация — текущий

Уже выполнено для Main API: Keycloak/JWT, `UserIdentity`, реальный `CurrentUserService`, автоматическое создание локального пользователя. Осталось:
1. Перевести ChatService на JWT authentication и реальную sender identity.
2. Реализовать авторизацию на уровне турнира для join, чтения истории и отправки сообщений.
3. Расширить gRPC contract для проверки прав конкретного пользователя, а не только существования турнира.
4. Защитить gRPC service-to-service authentication и ограничить доступ к внутренним endpoints.

#### Этап 2. Урезанная надёжность чата

- IdempotencyKey при отправке сообщений.
- Обработка неопределённого результата: MongoDB сохранила сообщение, но клиент не получил подтверждение; реализация поверх idempotency key.

#### Этап 3. Бизнес-функциональность турниров

- Match entity, Round Robin fixture generation (один круг), lifecycle и запись результата.
- Arena catalog CRUD и привязка турниров/матчей к аренам.
- Повторная оценка ограничения manager-to-one-team.

#### Этап 4. Production readiness (выбранный scope: задачи 20, 21, 22, 23, 25, 26)

- Health Checks для PostgreSQL/MongoDB/Redis/RabbitMQ; liveness/readiness.
- OpenTelemetry tracing, metrics и correlation IDs.
- Rate Limiting для API и Hub.
- GitHub Actions IntegrationTests с PostgreSQL/MongoDB services.
- Production-oriented Dockerfiles и Compose profile для backend services.
- Production secrets management и DB backup/restore.

Architecture dependency tests (24) и load tests (27) пока в backlog.

#### Этап 5. Клиентские приложения

- React + TypeScript Web.
- Общие TS API client/contracts/validation/platform utilities.
- React Native + Expo Mobile.
- SignalR chat integration.

#### Этап 6. Дополнительные задачи текущего scope

- Тесты конкурентной регистрации команд (capacity/waitlist consistency, transactions/concurrency).
- Централизованная обработка ошибок и propagation correlation ID между сервисами; рекомендуется поднять ближе к инфраструктурному этапу.
- Business metrics: турниры, регистрации, сообщения, processing errors/latencies.

### Отложенный backlog

- Полный E2E тест с двумя полноценными сервисами, PostgreSQL и MongoDB.
- MongoDB repository integration tests.
- Persist ChatMessageSynchronizer cursor между перезапусками клиента.
- NotificationService retry/dead-letter/replay/idempotency/failure tests.
- Architecture dependency tests (24).
- Load tests для API/gRPC/SignalR/history (27).
- REST API versioning and compatibility (33).
- Дополнительные Outbox failure scenarios: RabbitMQ outages, replay, stuck messages (34).
- Автоматическая `.proto` compatibility check (36).

Пункты backlog отложены, но не отменены.
---

## Принципы развития проекта

- Сначала определить владельца данных и границу ответственности, затем выбирать транспорт и хранилище.
- Не обращаться к базе данных другого сервиса напрямую.
- Не переносить бизнес-правила в контроллеры, SignalR Hub или инфраструктурные адаптеры.
- Не добавлять абстракции без понятной пользы и реального сценария замены/изоляции.
- Не считать retry гарантией надёжности без идемпотентности и понимания семантики операции.
- Для каждого нового сценария определять поведение при timeout, cancellation, повторной доставке и частичном отказе.
- Подтверждать архитектурные изменения тестами и обновлять эту документацию, если меняются границы сервисов, протоколы или владение данными.
