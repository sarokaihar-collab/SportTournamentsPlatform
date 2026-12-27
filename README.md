# SportsTournamentPlatform

Учебный backend-проект платформы для организации футбольных турниров. Основной фокус — проектирование и реализация серверной части на C#/.NET: бизнес-логика, PostgreSQL/EF Core, несколько хранилищ данных, межсервисное взаимодействие, фоновые процессы, real-time коммуникации, безопасность и тестирование.

> **Статус на 27 декабря 2026:** этап 1 «Безопасность и идентификация» завершён. Main API и ChatService используют Keycloak JWT; локальная identity пользователя разрешается через `UserIdentity`; внутренние gRPC-вызовы защищены service-to-service token; Main API принимает решение о доступе к чату на основе бизнес-связей; активные SignalR-подписки периодически перепроверяются и удаляются при отзыве доступа. Ручной сценарий с менеджером, организатором и отменой регистрации успешно проверен в локальном окружении.

## Содержание

- [Цели и область проекта](#цели-и-область-проекта)
- [Технологический стек](#технологический-стек)
- [Структура solution](#структура-solution)
- [Архитектура и границы сервисов](#архитектура-и-границы-сервисов)
- [Аутентификация и идентификация](#аутентификация-и-идентификация)
- [Авторизация чата по бизнес-правам](#авторизация-чата-по-бизнес-правам)
- [Управление активными SignalR-подписками](#управление-активными-signalr-подписками)
- [Схема взаимодействия](#схема-взаимодействия)
- [Хранение данных](#хранение-данных)
- [Надёжность и обработка ошибок](#надёжность-и-обработка-ошибок)
- [Локальная инфраструктура](#локальная-инфраструктура)
- [Сборка и тестирование](#сборка-и-тестирование)
- [Текущий статус и roadmap](#текущий-статус-и-roadmap)
- [Архитектурные принципы](#архитектурные-принципы)

Документы проекта:
- `docs/ARCHITECTURE.md` — расширенное описание архитектуры, принятых решений, ограничений и backlog; при обновлении архитектурных решений сверять этот документ с текущим README и последним handoff.
- `docs/SportsTournamentPlatform_Handoff_2026-12-27.md` — подробное состояние проекта на конец текущей рабочей сессии, тестовые сценарии и следующее действие.
- `docs/SportsTournamentPlatform_Backend_Theory_2026-12-27.md` — 50 теоретических тем по security, gRPC, SignalR, DI, background services и тестированию.

## Цели и область проекта

Платформа предназначена для создания и управления футбольными турнирами. В предметной области присутствуют турниры, организаторы, команды, менеджеры, игроки, регистрации и матчи. Дополнительно развивается общий чат турнира.

Проект используется для практического изучения backend-разработки на C#/.NET. Приоритет — корректные границы ответственности, доменные инварианты, работа с данными, устойчивость к сбоям, безопасность и проверяемость кода. Полноценный UI и DevOps не являются главным фокусом текущего этапа.

Текущий MVP чата предусматривает **один общий чат на турнир**. Личные сообщения, отдельные командные чаты, треды, реакции и вложения в текущий scope не входят.

## Технологический стек

| Область | Технологии | Назначение |
|---|---|---|
| Backend | C#, .NET 10, ASP.NET Core | Main API и отдельные backend-сервисы |
| Реляционные данные | PostgreSQL, EF Core | Бизнес-данные Main API и данные NotificationService |
| Документные данные | MongoDB | История сообщений ChatService |
| Кэширование | Redis, `IDistributedCache` | Распределённый кэш производных данных |
| Асинхронное взаимодействие | RabbitMQ, MassTransit, Outbox | Интеграционные события и обработка уведомлений |
| Real-time | SignalR | Доставка сообщений подключённым участникам чата |
| Identity | Keycloak, OpenID Connect, OAuth 2.0, JWT Bearer | Пользовательская и сервисная аутентификация |
| Внутренний RPC | gRPC, Protocol Buffers | Разрешение локальной identity и проверка бизнес-доступа ChatService через Main API |
| Тестирование | xUnit, ASP.NET Core TestServer, PostgreSQL test fixture | Unit и integration tests |
| Контейнеризация | Docker Compose | Локальная инфраструктура |

## Структура solution

| Проект | Ответственность |
|---|---|
| `SportTournaments.Api` | Основной ASP.NET Core REST API, gRPC server, authentication/authorization и composition root |
| `SportTournaments.Application` | Use cases, handlers, queries и интерфейсы доступа к данным/внешним зависимостям |
| `SportTournaments.Domain` | Доменная модель, бизнес-инварианты и правила предметной области |
| `SportTournaments.Infrastructure` | EF Core, PostgreSQL, Redis, Outbox и инфраструктурные адаптеры |
| `SportTournaments.Contracts` | Общие транспортные контракты, включая gRPC `.proto` |
| `SportTournaments.ChatService` | Отдельный ASP.NET Core сервис чата: SignalR Hub, HTTP API истории, MongoDB persistence, access checks и revocation worker |
| `SportTournaments.ChatClient` | Консольный клиент ручной проверки SignalR, reconnect и синхронизации истории; не production UI |
| `SportTournaments.NotificationService` | Асинхронный обработчик интеграционных событий и уведомлений |
| `SportTournaments.UnitTests` | Unit tests для Domain, Application, API adapters и ChatService |
| `SportTournaments.IntegrationTests` | Интеграционные проверки API, Infrastructure, PostgreSQL и gRPC |

### Зависимости основных слоёв

- `Application` → `Domain`.
- `Infrastructure` → `Application` + `Domain`.
- `Api` → `Application` + `Infrastructure`.
- `Contracts` содержит транспортные контракты и не должен превращаться в общий проект внутренних доменных сущностей.
- `ChatService` взаимодействует с Main API через gRPC, а не через прямую ссылку на его `DbContext` или таблицы.

Контроллеры и SignalR Hub являются входными адаптерами. Бизнес-правила доступа к турниру принадлежат Main API и не должны дублироваться в ChatService.

## Архитектура и границы сервисов

### Main API

Main API владеет основной бизнес-моделью и PostgreSQL-данными. Он отвечает за турниры, регистрации команд, пользователей и их локальные внешние identity. Main API также выступает gRPC server для внутренних запросов ChatService.

Основные обязанности:
- создание и получение турниров;
- управление регистрацией команд и доменными состояниями;
- применение правил доступа к турнирам;
- хранение `User` и `UserIdentity`;
- публикация интеграционных событий через Outbox/RabbitMQ.

### ChatService

ChatService — самостоятельный backend-сервис, владеющий историей сообщений в MongoDB. Он предоставляет SignalR Hub `/hubs/chat` и HTTP endpoints для чтения истории, проверяет JWT пользователя и обращается к Main API по gRPC за локальной identity и бизнес-решением о доступе.

Основные обязанности:
- проверка аутентификации пользователя при SignalR/HTTP обращении;
- получение локального `UserId` через gRPC identity resolution;
- проверка доступа к конкретному турниру перед Join, Send и history read;
- управление SignalR-группами `tournament:{tournamentId:N}`;
- сохранение сообщений и рассылка после persistence;
- периодическая перепроверка уже активных подписок и удаление потерявших доступ соединений.

### NotificationService

NotificationService независимо обрабатывает интеграционные события, полученные через RabbitMQ. Main API использует Outbox, чтобы атомарно сохранить бизнес-изменение и запись о событии в одной транзакции; publisher передаёт событие брокеру. NotificationService владеет собственным состоянием доставки и не должен читать таблицы Main API напрямую.

## Аутентификация и идентификация

### Keycloak Realm и clients

Используется Realm `sports-tournament`.

| Client | Назначение | Тип |
|---|---|---|
| `sports-tournament-web` | Пользовательский вход из web/Postman | Public client, Authorization Code + PKCE |
| `sports-tournament-api` | Audience основного REST API и внутреннего gRPC resource server | Confidential/resource client; browser login не используется |
| `sports-tournament-chat-service` | Сервисная identity ChatService для вызова Main API | Confidential client, Service Account / Client Credentials |

Access token пользователя содержит audience для API, к которому он обращается. Токен ChatService для gRPC — отдельный service token и не заменяет пользовательскую identity.

### Main API JWT Bearer

Main API проверяет пользовательский JWT через JwtBearer:
- `Authority` указывает на `http://localhost:8080/realms/sports-tournament` в локальном Development;
- `Audience` — `sports-tournament-api`;
- `RequireHttpsMetadata` разрешает HTTP metadata только в Development; production обязан использовать HTTPS;
- стандартная проверка подписи, issuer, audience и срока действия выполняется middleware.

### Локальная identity

В PostgreSQL внешняя identity отделена от локального пользователя:

- `User` — внутренний пользователь приложения с собственным `Guid Id`;
- `UserIdentity` — связь локального `UserId` с `(Issuer, Subject)` внешнего identity provider.

`KeycloakCurrentUserService` реализует `ICurrentUserService` в API. При первом аутентифицированном запросе он разрешает или создаёт пользователя и `UserIdentity`; дальнейшие бизнес-сущности используют внутренний `User.Id`. Уникальный индекс `(Issuer, Subject)` защищает mapping от дублирования при конкурентном первом входе.

Email не используется для автоматического объединения аккаунтов. `Email` и `DisplayName` — атрибуты профиля, а не устойчивый ключ внешней identity.

### Service-to-service authentication

ChatService получает service access token от Keycloak через Client Credentials Grant с помощью `KeycloakServiceAccessTokenProvider`. При gRPC вызове token добавляется в `Authorization` metadata. Main API сначала валидирует JWT, а отдельная policy `ChatServiceOnly` требует `azp = sports-tournament-chat-service` на mapped gRPC service.

Policy ограничена gRPC endpoint и не заменяет авторизацию конечного пользователя на уровне турнира. Решение о доступе всё равно вычисляется Main API по локальному `UserId`.

## Авторизация чата по бизнес-правам

### Правила доступа

- **Организатор турнира** имеет доступ к чату независимо от регистраций.
- **Менеджер команды** имеет доступ только если его команда зарегистрирована в данном турнире со статусом `Confirmed`.
- `Waitlisted` и `Cancelled` не дают менеджеру доступ.
- Будущая проверка игроков должна выдавать доступ игроку только при членстве в команде с подтверждённой регистрацией; модель `TeamPlayer` ещё не реализована.
- Роль пользователя контекстная: пользователь может быть организатором одного турнира и менеджером/игроком в другом.

### Где выполняется проверка

Main API предоставляет gRPC операции:

- `ResolveUserIdentity(Issuer, Subject)` — находит локального пользователя и возвращает `UserId`/`DisplayName`.
- `CheckTournamentUserAccess(TournamentId, UserId)` — проверяет бизнес-доступ к чату.
- `CheckTournamentExists(TournamentId)` — отдельная операция проверки существования турнира, сохранённая в контракте.

`TournamentChatAccessQuery` размещён в Infrastructure и использует `PlatformDbContext`. Проверка основывается на альтернативе: `Tournament.OrganizerId == UserId` либо существует `TeamManagerAssignment` пользователя и `TournamentRegistration` той же команды в этом турнире со статусом `Confirmed`. Для проверки используется query через `AnyAsync`; доступ не кэшируется, так как права могут изменяться.

ChatService проверяет право в `JoinTournament`, `SendMessage` и обоих HTTP endpoints истории. `[Authorize]` подтверждает аутентификацию, но не заменяет проверку бизнес-прав.

## Управление активными SignalR-подписками

Проверки только на входе недостаточно: пользователь может потерять право доступа, не закрывая WebSocket. Пока connection остаётся в SignalR-группе, он продолжит получать group broadcasts. Для этого в ChatService реализован периодический отзыв активных подписок.

### Connection tracker

`TournamentChatConnectionTracker` — Singleton с потокобезопасным `ConcurrentDictionary`. Ключ — `(ConnectionId, TournamentId)`, значение содержит `ConnectionId`, `TournamentId`, `UserId`. Поддерживаются добавление, удаление одной подписки, очистка всех подписок соединения и получение snapshot.

`JoinTournament` сначала проверяет право и добавляет connection в SignalR-группу, затем регистрирует подписку в tracker. `LeaveTournament` удаляет connection из группы и очищает запись. `OnDisconnectedAsync` удаляет все записи конкретного `ConnectionId`.

### Background revocation checker

- `TournamentChatAccessRevocationChecker` выполняет одну проверку снимка активных подписок.
- Подписки группируются по `(TournamentId, UserId)`, чтобы не делать повторный gRPC запрос для нескольких соединений одного пользователя в одном турнире.
- При `allowed = false` checker удаляет все соответствующие connections из SignalR-группы и затем очищает записи tracker.
- При временной ошибке Main API подписки сохраняются; техническая ошибка не считается доказательством потери бизнес-права.
- `TournamentChatAccessRevocationService` — `BackgroundService`, который запускает checker через `PeriodicTimer` с интервалом 30 секунд.
- Для получения scoped `ITournamentChatAccessService` checker создаёт DI scope через `IServiceScopeFactory`.

Это eventual revocation с ограниченным временным окном: обнаружение отзыва обычно занимает до одного интервала плюс время gRPC-проверок. Текущий tracker локален одному процессу ChatService; для горизонтального масштабирования потребуется распределённый механизм отслеживания подключений/распространения отзыва.

## Схема взаимодействия

```mermaid
flowchart LR
    UserClient["Web / ChatClient"]
    Keycloak["Keycloak\nRealm: sports-tournament"]

    subgraph Main["Main API"]
        Rest["REST API\nJWT Bearer"]
        Identity["KeycloakCurrentUserService"]
        Grpc["TournamentGrpcService\nChatServiceOnly policy"]
        AccessQuery["TournamentChatAccessQuery"]
        Db["EF Core / PlatformDbContext"]
        Rest --> Identity
        Grpc --> AccessQuery --> Db
    end

    subgraph Chat["ChatService"]
        Hub["SignalR ChatHub"]
        History["HTTP Chat Messages API"]
        Tracker["TournamentChatConnectionTracker"]
        Checker["Access Revocation Checker"]
        MongoRepo["ChatMessageRepository"]
        Hub --> MongoRepo
        History --> MongoRepo
        Hub --> Tracker
        Checker --> Tracker
        Checker --> Hub
    end

    PostgreSQL[("PostgreSQL")]
    MongoDB[("MongoDB")]
    ServiceToken["Service access token\nClient Credentials"]

    UserClient -->|"OIDC Authorization Code + PKCE"| Keycloak
    UserClient -->|"User JWT / SignalR"| Hub
    UserClient -->|"User JWT / HTTP history"| History
    UserClient -->|"User JWT / REST"| Rest
    Rest <-->|"OIDC discovery / JWKS"| Keycloak
    Hub -->|"ResolveUserIdentity / CheckTournamentUserAccess"| Grpc
    History -->|"ResolveUserIdentity / CheckTournamentUserAccess"| Grpc
    Checker -->|"Periodic gRPC access checks"| Grpc
    ServiceToken --> Grpc
    Db --> PostgreSQL
    MongoRepo --> MongoDB
```

### Типы взаимодействия

| Механизм | Модель | Пример |
|---|---|---|
| REST / HTTP + JSON | Синхронный request/response | Клиент → Main API; ChatClient → ChatService history |
| gRPC + Protobuf | Типизированный синхронный RPC | ChatService → Main API identity/access checks |
| RabbitMQ + MassTransit | Асинхронные события | Main API → NotificationService |
| SignalR | Real-time push | ChatService → группа турнира |

## Хранение данных

| Данные | Владелец | Хранилище |
|---|---|---|
| Турниры, команды, регистрации, пользователи и business identity | Main API | PostgreSQL |
| История чата | ChatService | MongoDB (`sports_tournament_chat`) |
| Состояние доставки уведомлений | NotificationService | PostgreSQL |
| Кэшируемые данные | Сервис-владелец исходных данных | Redis |
| Интеграционные события | Публикующий сервис / broker contract | Outbox + RabbitMQ |

ChatService не читает таблицы Main API. `ChatMessageRepository` хранит документы сообщений; отправка выполняется по принципу **persist first, broadcast second**. Для истории применяется cursor-based pagination по `(SentAtUtc, ObjectId)`, а синхронизация после reconnect использует HTTP API.

## Надёжность и обработка ошибок

- Сетевой вызов другого сервиса рассматривается как потенциально медленный и ненадёжный: нужны timeout/deadline, cancellation и безопасная обработка ошибок.
- `allowed = false` — успешное решение об отсутствии права; gRPC unavailable/timeout — невозможность получить решение. Эти состояния не должны смешиваться.
- В фоновой перепроверке временная ошибка Main API логируется, но не отзывает доступ автоматически; проверка будет повторена в следующем цикле.
- Ожидаемая отмена по `CancellationToken` должна пробрасываться, а не превращаться в generic error.
- SignalR обеспечивает online-доставку, MongoDB остаётся источником истории; клиент повторно вступает в группу и синхронизирует пропущенные сообщения после reconnect.
- Повтор отправки сообщения без idempotency key может создать дубликат; именно поэтому идемпотентность является следующим этапом разработки.
- Текущий deduplication window ChatClient ограничен последними 10 000 message IDs и живёт в памяти процесса; cursor синхронизации также не является долговременным состоянием между перезапусками клиента.

## Локальная инфраструктура

Compose project name: `sportstournamentplatform` — сохранять.

| Компонент | Container | Host endpoint | Назначение |
|---|---|---|---|
| PostgreSQL | `sports-tournament-postgres` | `127.0.0.1:5433` | Main API и service databases |
| Redis | `sports-tournament-redis` | `127.0.0.1:6379` | Distributed cache |
| RabbitMQ | `sports-tournament-rabbitmq` | `127.0.0.1:5672`, management `15672` | Broker |
| MongoDB | `sports-tournament-mongodb` | `127.0.0.1:27017` | Chat persistence |
| Keycloak 26.8.1 | `sports-tournament-keycloak` | `127.0.0.1:8080` | Identity provider |

Известные базы:
- `sports_tournament` — Main API;
- `sports_tournament_chat` — ChatService;
- `sport_tournaments_notification_service` — NotificationService;
- `keycloak` — Keycloak;
- `sports_tournament_integration_tests` — отдельная БД IntegrationTests.

Порты API следует проверять по текущему `launchSettings.json`; ранее использовались HTTP `5132` и HTTPS `7166`. Postman callback: `https://oauth.pstmn.io/v1/browser-callback`; planned Vite port: `5173`.

`.env` исключён из Git. Секреты, client secrets, пароли, access tokens и connection strings не включать в исходники, README, логи или commits. Для локальных настроек использовать User Secrets/environment variables. Изменение bootstrap environment variables PostgreSQL не меняет автоматически роли/пароли в уже созданном volume.

## Сборка и тестирование

Из корня репозитория:

```powershell
# Restore
dotnet restore .\SportTournamentsPlatform.sln

# Build
dotnet build .\SportTournamentsPlatform.sln

# Unit tests
dotnet test .\tests\SportTournaments.UnitTests\SportTournaments.UnitTests.csproj

# Integration tests
dotnet test .\tests\SportTournaments.IntegrationTests\SportTournaments.IntegrationTests.csproj
```

IntegrationTests используют отдельную PostgreSQL database через `SPORTS_TOURNAMENT_TEST_CONNECTION`; не направлять эту переменную на основную `sports_tournament`. ChatService требует локальные настройки MongoDB и service authentication в User Secrets.

### Тестовое покрытие security/revocation

В рамках этапа 1 добавлены/обновлены тесты для:
- `KeycloakCurrentUserService` и конкурентного создания `UserIdentity`;
- `TournamentGrpcService` и policy допуска только ChatService service account;
- `TournamentChatAccessQuery` с правилами organizer/confirmed manager;
- `ChatMessagesController` — аутентификация, identity resolution, запрет доступа, history pagination и cancellation;
- `ChatHub` — проверки доступа, регистрация/удаление подписок, disconnect cleanup;
- `TournamentChatConnectionTracker` — thread-safe registration/removal semantics;
- `TournamentChatAccessRevocationChecker` — разрешение/отзыв, несколько подключений и ошибки инфраструктуры.

Пользователь подтвердил зелёный результат новых и обновлённых UnitTests. Вручную проверен сквозной сценарий с двумя Keycloak-пользователями: manager при `Confirmed` подключается и отправляет сообщения; после перехода регистрации в `Cancelled` теряет возможность получать/отправлять сообщения, а organizer продолжает пользоваться чатом.

### Ручная проверка отзыва доступа

Для проверки использовался локальный турнир `Auth full test`, отдельные пользователи organizer и `test-manager`, команда и регистрация со статусом `Confirmed`. После изменения registration status на `Cancelled` фоновый checker удалил активное соединение менеджера из SignalR-группы. Тестовые записи остались в локальной БД с регистрацией `Cancelled`; production данных это не касается.

При отладке breakpoints, задерживающие обработку более чем на 30 секунд, могут вызвать SignalR server timeout. В проверенном сценарии automatic reconnect, повторный Join и history synchronization восстановили работу; пауза debugger не является нормальной нагрузочной характеристикой приложения.

## Текущий статус и roadmap

### Этап 1. Безопасность и идентификация — завершён

- [x] Keycloak Realm, clients, audience и user JWT для Main API/ChatService.
- [x] `UserIdentity` (`Issuer + Subject`) и локальный `User` mapping.
- [x] Реальный Main API `ICurrentUserService` и first-login provisioning.
- [x] Аутентифицированная sender identity в ChatHub.
- [x] User-aware authorization для Join, Send и чтения истории.
- [x] Защита gRPC service-to-service через ChatService service token и policy Main API.
- [x] Проверка membership/access по бизнес-связям турнира.
- [x] Активный SignalR access revocation при изменении registration status.
- [x] Unit tests и ручная сквозная проверка с organizer и manager.

### Этап 2. Надёжность чата — следующий

Scope намеренно ограничен двумя связанными задачами:

1. **Idempotency key для отправки сообщения.** Повторный запрос с тем же ключом не должен создавать второй MongoDB document. Уникальный scope ключа (например, `TournamentId + SenderUserId + IdempotencyKey`) нужно утвердить после просмотра текущего document/repository и требований к клиенту.
2. **Обработка неопределённого результата.** MongoDB могла сохранить документ, но клиент не получил подтверждение из-за timeout/disconnect. Повтор с тем же idempotency key должен возвращать/находить результат первой операции, не создавая duplicate.

Вторую задачу реализовывать поверх первой. Не заявлять exactly-once SignalR delivery; цель — идемпотентная persistence operation и возможность восстановления истории.

### Этап 3. Бизнес-функциональность турниров

- Match entity и связь с Tournament/Teams.
- Round Robin fixture generation (один круг).
- Match lifecycle и result recording.
- Arena catalog CRUD и привязка матчей/турниров к аренам.
- Повторная оценка ограничения manager-to-one-team.

### Этап 4. Production readiness — выбранные пункты 20, 21, 22, 23, 25, 26

- Health Checks PostgreSQL/MongoDB/Redis/RabbitMQ, liveness/readiness.
- OpenTelemetry tracing, metrics и correlation IDs.
- Rate Limiting для API и Hub.
- IntegrationTests в GitHub Actions с PostgreSQL/MongoDB services.
- Production-oriented Dockerfiles и Compose profile для backend services.
- Production secrets management и database backup/restore.

Architecture dependency tests и load tests остаются отложенными.

### Этап 5. Клиентские приложения

- React + TypeScript Web.
- Общие TypeScript API client/contracts/validation/platform utilities.
- React Native + Expo Mobile.
- SignalR chat integration.

### Этап 6. Дополнительные задачи текущего scope

- Concurrent team registration tests (capacity/waitlist consistency, transactions/concurrency).
- Centralized error handling и correlation ID propagation между сервисами.
- Business metrics: количество турниров/регистраций/сообщений, ошибки и processing latency.

### Backlog — не отменён

- Полный E2E тест двух сервисов с PostgreSQL и MongoDB.
- MongoDB repository integration tests.
- Durable cursor ChatMessageSynchronizer между перезапусками ChatClient.
- NotificationService retry/dead-letter/replay/idempotency/failure tests.
- Architecture dependency tests и load tests.
- REST API versioning и `.proto` compatibility checks.
- Дополнительные Outbox failure scenarios.
- Будущая консолидация `ResolveUserIdentity` и `CheckTournamentUserAccess` в один `CheckTournamentChatAccess` RPC.
- Распределённое отслеживание/revocation SignalR connections при горизонтальном масштабировании ChatService.

## Архитектурные принципы

- Сначала определить владельца данных и границу ответственности, затем выбирать транспорт и хранилище.
- Не обращаться напрямую к базе другого сервиса.
- Не переносить бизнес-правила в контроллеры, SignalR Hub или инфраструктурные адаптеры.
- Не добавлять абстракции без понятной пользы и реального сценария.
- Не считать SignalR group механизмом авторизации.
- Не считать retry гарантией надёжности без идемпотентности и понимания семантики операции.
- Для каждого сетевого сценария определить поведение при timeout, cancellation, повторе и частичном отказе.
- Подтверждать архитектурные изменения тестами и обновлять документацию при изменении контрактов, границ сервисов или владения данными.
