# SportsTournamentPlatform

Учебный backend-проект платформы для организации футбольных турниров. Основной фокус — проектирование и реализация серверной части на C#/.NET: доменная модель и бизнес-правила, ASP.NET Core, PostgreSQL/EF Core, несколько хранилищ данных, межсервисное взаимодействие, фоновые процессы, real-time коммуникации, безопасность и тестирование.

> **Статус на 29 декабря 2026:** этап 1 «Безопасность и идентификация» завершён; этап 2 «Надёжность чата и межсервисного взаимодействия» закрыт в согласованном MVP-scope. Реализованы Keycloak/JWT authentication, локальная identity mapping, авторизация чата по бизнес-правам турнира, service-to-service authentication для gRPC, периодическая проверка активных SignalR-подписок, идемпотентная запись сообщений в MongoDB и объединённый RPC `CheckTournamentChatAccess`. Развитие ChatService и Keycloak на данном этапе приостановлено; дополнительные задачи сохранены в backlog. Следующий активный этап — **этап 3: бизнес-функциональность турниров**.

Commit/push изменений последней рабочей сессии не подтверждены. Перед фиксацией необходимо проверить `git status` и diff в Visual Studio.

## Содержание

- [Цели и scope](#цели-и-scope)
- [Технологический стек](#технологический-стек)
- [Структура solution](#структура-solution)
- [Архитектура и границы сервисов](#архитектура-и-границы-сервисов)
- [Владение данными](#владение-данными)
- [Аутентификация и идентификация](#аутентификация-и-идентификация)
- [Авторизация чата](#авторизация-чата)
- [ChatService: SignalR и история сообщений](#chatservice-signalr-и-история-сообщений)
- [Идемпотентность отправки сообщений](#идемпотентность-отправки-сообщений)
- [Межсервисное взаимодействие](#межсервисное-взаимодействие)
- [Надёжность и обработка ошибок](#надёжность-и-обработка-ошибок)
- [Локальная инфраструктура](#локальная-инфраструктура)
- [Конфигурация и секреты](#конфигурация-и-секреты)
- [Сборка и тестирование](#сборка-и-тестирование)
- [Текущий статус и roadmap](#текущий-статус-и-roadmap)
- [Backlog](#backlog)
- [Документация проекта](#документация-проекта)
- [Архитектурные принципы и рабочие договорённости](#архитектурные-принципы-и-рабочие-договорённости)

## Цели и scope

Платформа предназначена для создания и управления футбольными турнирами. В предметной области присутствуют турниры, организаторы, команды, менеджеры, игроки, регистрации, матчи и арены. Дополнительно реализован общий чат турнира.

Проект используется для практического изучения backend-разработки на современном .NET. Приоритеты: корректные границы ответственности, доменные инварианты, транзакции и конкурентный доступ к данным, устойчивость к сбоям, безопасность, наблюдаемость и проверяемость кода. Полноценный UI и DevOps не являются главным фокусом текущего этапа.

Текущий MVP чата предусматривает **один общий чат на турнир**. Личные сообщения, отдельные командные чаты, threads, reactions и attachments в текущий scope не входят.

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
| Внутренний RPC | gRPC, Protocol Buffers | Разрешение локальной identity и бизнес-проверка доступа ChatService через Main API |
| Тестирование | xUnit, ASP.NET Core TestServer, PostgreSQL test fixture | Unit и integration tests |
| Контейнеризация | Docker Compose | Локальная инфраструктура |

Версии NuGet-пакетов следует сверять с `.csproj` и central package management, если он используется в актуальной ветке. SDK закреплён через `global.json`: `10.0.402`.

## Структура solution

| Проект | Ответственность |
|---|---|
| `SportTournaments.Api` | Основной ASP.NET Core REST API, gRPC server, authentication/authorization и composition root |
| `SportTournaments.Application` | Use cases, handlers, queries и интерфейсы прикладного уровня |
| `SportTournaments.Domain` | Доменная модель, бизнес-инварианты и правила предметной области |
| `SportTournaments.Infrastructure` | EF Core, PostgreSQL, Redis, Outbox и инфраструктурные адаптеры |
| `SportTournaments.Contracts` | Общие транспортные контракты, включая gRPC `.proto` |
| `SportTournaments.ChatService` | Отдельный ASP.NET Core сервис чата: SignalR Hub, HTTP API истории, MongoDB persistence, access checks и revocation worker |
| `SportTournaments.ChatClient` | Консольный клиент ручной проверки SignalR, reconnect, повторной отправки и синхронизации истории; не production UI и не библиотека для React |
| `SportTournaments.NotificationService` | Асинхронный обработчик интеграционных событий и уведомлений |
| `SportTournaments.UnitTests` | Unit tests для Domain, Application, API adapters и ChatService |
| `SportTournaments.IntegrationTests` | Интеграционные проверки API, Infrastructure, PostgreSQL и gRPC |

### Зависимости основных слоёв

- `Application` → `Domain`.
- `Infrastructure` → `Application` + `Domain`.
- `Api` → `Application` + `Infrastructure`.
- `Contracts` содержит транспортные контракты и не должен превращаться в общий проект внутренних доменных сущностей.
- `ChatService` взаимодействует с Main API через gRPC, а не через прямую ссылку на его `DbContext` или таблицы.

Контроллеры и SignalR Hub являются входными адаптерами. Бизнес-правила турниров и решение о доступе к ним принадлежат Main API; ChatService отвечает за transport, persistence сообщений и realtime delivery.

## Архитектура и границы сервисов

### Main API

Main API владеет основной бизнес-моделью и PostgreSQL-данными. Он отвечает за турниры, команды и регистрации, пользователей и их локальные внешние identity. Main API также выступает gRPC server для внутренних запросов ChatService.

Основные обязанности:
- создание и получение турниров и применение правил предметной области;
- управление состояниями регистрации команд;
- хранение `User` и `UserIdentity`;
- вычисление бизнес-доступа пользователя к чату турнира;
- публикация интеграционных событий через Outbox/RabbitMQ.

### ChatService

ChatService — самостоятельный backend-сервис, владеющий историей сообщений в MongoDB. Он предоставляет SignalR Hub `/hubs/chat` и HTTP endpoints для чтения истории, проверяет JWT пользователя и обращается к Main API по gRPC за локальной identity и решением о доступе.

Основные обязанности:
- аутентификация пользователя на защищённых HTTP/SignalR входах;
- получение локального `UserId` через gRPC;
- проверка права на конкретный турнир перед Join, Send и history read;
- управление SignalR-группами `tournament:{tournamentId:N}`;
- идемпотентное сохранение сообщений и рассылка после persistence;
- периодическая перепроверка уже активных подписок и удаление соединений, потерявших доступ.

### NotificationService

NotificationService независимо обрабатывает интеграционные события, полученные через RabbitMQ. Main API использует Outbox, чтобы атомарно сохранить бизнес-изменение и запись о событии в одной транзакции; publisher передаёт событие брокеру. NotificationService владеет собственным состоянием доставки и не должен читать таблицы Main API напрямую.

## Владение данными

| Данные | Владелец | Хранилище |
|---|---|---|
| Tournament, Team, registrations, User, UserIdentity | Main API | PostgreSQL |
| Chat messages и их курсоры/идентификаторы | ChatService | MongoDB |
| Cache entries | Infrastructure/Main API | Redis |
| Интеграционные события и состояние их обработки | Main API / NotificationService по своей границе ответственности | PostgreSQL + RabbitMQ |
| Realm, clients, users и service accounts | Keycloak | Отдельная PostgreSQL database `keycloak` |

Нельзя обходить границы сервисов прямым чтением чужой базы. Например, ChatService не должен подключаться к PostgreSQL Main API, чтобы самостоятельно вычислять права пользователя: он использует внутренний gRPC contract.

## Аутентификация и идентификация

### Keycloak Realm и clients

Используется Realm `sports-tournament`.

| Client | Назначение | Тип |
|---|---|---|
| `sports-tournament-web` | Пользовательский вход из web/Postman | Public client, Authorization Code + PKCE (S256) |
| `sports-tournament-api` | Audience основного REST API и внутреннего gRPC resource server | Resource/API client; browser login не используется |
| `sports-tournament-chat-service` | Сервисная identity ChatService для вызова Main API | Confidential client, Service Account / Client Credentials |

Пользовательский access token и service-account token имеют разные назначения. Первый представляет пользователя и используется для доступа к защищённым пользовательским endpoint. Второй представляет сам ChatService при обращении к внутреннему gRPC endpoint Main API.

### Main API JWT Bearer

Main API проверяет пользовательский JWT через JwtBearer:
- `Authority` в локальном Development указывает на `http://localhost:8080/realms/sports-tournament`;
- `Audience` — `sports-tournament-api`;
- HTTP metadata допускается только в Development; production должен использовать HTTPS;
- middleware проверяет подпись, issuer, audience и срок действия токена.

В pipeline `UseAuthentication()` располагается перед `UseAuthorization()`.

### Локальная identity

В PostgreSQL внешняя identity отделена от локального пользователя:

- `User` — внутренний пользователь приложения с собственным `Guid Id`;
- `UserIdentity` — связь локального `UserId` с `(Issuer, Subject)` внешнего identity provider.

`KeycloakCurrentUserService` реализует `ICurrentUserService` в API. При первом аутентифицированном запросе он разрешает или создаёт пользователя и `UserIdentity`; дальнейшие бизнес-сущности используют внутренний `User.Id`. Уникальный индекс `(Issuer, Subject)` защищает mapping от дублирования при конкурентном первом входе. При конфликте вставки repository отсоединяет неудачный tracked candidate и повторно ищет победившую identity.

Email не используется для автоматического объединения аккаунтов. `Email` и `DisplayName` — атрибуты профиля, а не устойчивый ключ внешней identity. Синхронизация профиля после первого входа и требования к `email_verified` остаются отдельными вопросами backlog.

### Service-to-service authentication

ChatService получает service access token от Keycloak через Client Credentials Grant посредством `KeycloakServiceAccessTokenProvider`. При gRPC вызове token добавляется в `Authorization` metadata. Main API сначала валидирует JWT, а policy `ChatServiceOnly` требует `azp = sports-tournament-chat-service` на mapped gRPC service.

Service token подтверждает вызывающий сервис, но не права конечного пользователя. Решение о доступе к чату отдельно вычисляется Main API по локальному `UserId` и бизнес-связям турнира.

`KeycloakServiceAccessTokenProvider` остаётся в текущей реализации. Его дополнительная отказоустойчивость, конкурентное обновление и secret rotation сознательно отложены в backlog; production hardening Keycloak также не считается завершённым.

## Авторизация чата

### Бизнес-правила доступа

- **Организатор турнира** имеет доступ к чату независимо от регистраций.
- **Менеджер команды** имеет доступ только если его команда зарегистрирована в данном турнире со статусом `Confirmed`.
- `Waitlisted` и `Cancelled` не дают менеджеру доступ.
- Будущая проверка игроков должна выдавать доступ игроку только при членстве в команде с подтверждённой регистрацией; модель `TeamPlayer` ещё не реализована.
- Роль пользователя контекстная: пользователь может быть организатором одного турнира и менеджером/игроком в другом.

### Где выполняется проверка

Main API предоставляет `ITournamentChatAccessQuery`, реализация которого использует `PlatformDbContext`. Доступ предоставляется, если пользователь является организатором турнира либо назначен менеджером команды, имеющей регистрацию в этом турнире со статусом `Confirmed`.

Проверка бизнес-доступа не кэшируется: регистрация может перейти из `Confirmed` в `Cancelled`, поэтому решение должно учитывать актуальное состояние базы. Для проверки наличия связанных записей используется запрос, не загружающий целые графы сущностей без необходимости.

### Объединённый gRPC RPC

Для первоначальной авторизации добавлен `CheckTournamentChatAccess`, который принимает:
- `TournamentId`;
- внешний `Issuer`;
- внешний `Subject`.

Main API проверяет issuer относительно настроенного Authentication Authority, находит локального пользователя и выполняет проверку доступа к указанному турниру. Ответ содержит статус и, когда пользователь найден, его локальные `UserId` и `DisplayName`.

Статусы контракта:
- `USER_NOT_FOUND`;
- `TOURNAMENT_NOT_FOUND`;
- `ACCESS_DENIED`;
- `ACCESS_GRANTED`.

Такой контракт сокращает количество последовательных gRPC round-trip при первом обращении и сохраняет владение identity/business rules на стороне Main API. При этом результат проверки доступа не кэшируется как бессрочное разрешение.

Существующие RPC `ResolveUserIdentity`, `CheckTournamentUserAccess` и `CheckTournamentExists` не удалялись автоматически. В частности, `CheckTournamentUserAccess` используется периодическим checker для повторной проверки уже активных SignalR-подписок. Удалять старые методы можно только после проверки всех вызывающих сторон.

## ChatService: SignalR и история сообщений

### SignalR Hub

Hub endpoint: `/hubs/chat`.

Основные методы:
- `JoinTournament(Guid tournamentId)` — проверяет доступ и добавляет соединение в группу турнира;
- `LeaveTournament(Guid tournamentId)` — удаляет соединение из группы;
- `SendMessage(Guid tournamentId, Guid clientMessageId, string text)` — проверяет доступ, сохраняет сообщение идемпотентно и отправляет realtime broadcast.

Имя группы формируется централизованно через `TournamentChatGroupNames.ForTournament(Guid)`: `tournament:{tournamentId:N}`. SignalR group — механизм маршрутизации, а не security boundary: факт членства в группе сам по себе не предоставляет право доступа к бизнес-операциям.

### Identity cache и повторная проверка прав

При первом обращении на SignalR connection ChatHub использует `CheckTournamentChatAccess` для получения локальной identity и первичного решения о доступе. Разрешённая identity кэшируется в `Context.Items` в пределах соединения. При последующих операциях локальный `UserId` переиспользуется, но право на конкретный турнир проверяется повторно через `CheckTournamentUserAccess`.

Такое разделение не смешивает две вещи: identity пользователя стабильна в рамках соединения, а бизнес-права могут меняться в течение его жизни.

### HTTP API истории и cursor pagination

ChatService предоставляет endpoints вида:
- `GET /api/tournaments/{tournamentId}/messages` — получение страницы истории;
- `GET /api/tournaments/{tournamentId}/messages/after` — получение сообщений после cursor.

Ограничения текущего контракта:
- размер страницы по умолчанию — 50;
- максимальный размер страницы — 100;
- cursor использует пару `SentAtUtc + ObjectId`;
- оба компонента cursor должны присутствовать вместе;
- невалидные идентификаторы и курсоры приводят к контролируемому ответу 400.

Составной cursor обеспечивает устойчивое упорядочивание при совпадающем `SentAtUtc`: `ObjectId` выступает tie-breaker. История сохраняется в MongoDB; SignalR не является durable storage. Если broadcast не дошёл до клиента, он может восстановить сообщения через history/synchronization API.

### MongoDB document и индексы

Коллекция: `chat_messages`, база: `sports_tournament_chat`.

Документ сообщения хранит как минимум:
- `Id` — MongoDB `ObjectId`;
- `TournamentId`;
- `SenderUserId` и `SenderDisplayName`;
- `ClientMessageId` — клиентский ключ идемпотентности;
- `Text`;
- `SentAtUtc`.

Для `Guid` используется BSON standard representation. Индекс истории поддерживает выборку по турниру и сортировку по времени/идентификатору. Уникальный compound index защищает scope ключа идемпотентности `(TournamentId, SenderUserId, ClientMessageId)`.

## Идемпотентность отправки сообщений

Каждый вызов `SendMessage` содержит `ClientMessageId` — устойчивый идентификатор попытки отправки, созданный клиентом. При сетевом timeout или потере подтверждения клиент должен повторить запрос с тем же идентификатором, а не генерировать новый.

`ChatMessageRepository.SaveIdempotentlyAsync` обеспечивает следующее поведение:

1. При первом запросе сообщение вставляется в MongoDB.
2. Повтор с тем же `(TournamentId, SenderUserId, ClientMessageId)` и тем же нормализованным текстом возвращает уже сохранённый документ.
3. Повторное использование того же ключа с другим текстом приводит к `ChatMessageIdempotencyConflictException` и контролируемой ошибке Hub.
4. Конкурирующие одинаковые запросы разрешаются уникальным индексом MongoDB; после duplicate-key repository читает сохранённый документ по тому же compound key.
5. Если duplicate-key относится не к ожидаемому ключу либо найти соответствующий документ не удалось, исходная ошибка не маскируется.

При повторном запросе Hub возвращает и повторно рассылает DTO исходного сохранённого сообщения, включая исходные `ObjectId` и `SentAtUtc`. Realtime-клиент должен уметь дедуплицировать повторный `ReceiveMessage` по идентификатору сообщения. Это обеспечивает идемпотентную persistence operation и повторное получение результата, но не является гарантией exactly-once delivery по сети.

Инициализатор индексов также backfill-ит старые документы, у которых отсутствует `ClientMessageId`, выдавая каждому такой записи собственный идентификатор до создания уникального индекса. Повторный запуск инициализатора не должен порождать новые значения для уже заполненных записей.

### Подтверждённая ручная проверка

В локальном окружении проверены сценарии с двумя SignalR ChatClient connections:
- обычная отправка создаёт один документ;
- повтор с прежним `ClientMessageId` и тем же текстом возвращает исходный идентификатор сообщения и не создаёт дубликат;
- тот же ключ с другим текстом отклоняется;
- параллельные одинаковые запросы приводят к одной записи MongoDB;
- повторные realtime события могут прийти клиенту, поэтому диагностический ChatClient выполняет дедупликацию.

После появления React/TypeScript клиента эти сценарии, особенно неопределённый исход (MongoDB сохранила сообщение, но клиент не получил acknowledgement), необходимо повторить с реальным браузерным клиентом.

## Межсервисное взаимодействие

### gRPC: ChatService → Main API

gRPC используется для синхронных запросов, результат которых необходим до выполнения операции чата. Main API остаётся владельцем данных пользователя, турнира, регистрации и бизнес-доступа.

В текущем контракте присутствуют:
- `CheckTournamentChatAccess` — первоначальное разрешение identity и проверка права доступа;
- `CheckTournamentUserAccess` — повторная проверка уже известной локальной identity, в том числе для active connection revocation;
- `ResolveUserIdentity` — отдельное разрешение identity для сценариев, где оно требуется;
- `CheckTournamentExists` — самостоятельная проверка существования турнира.

Вызовы защищаются service-account token ChatService. В `TournamentChatAccessService` объединённый вызов использует ограниченный deadline; отмена caller token преобразуется в корректную отмену операции, а техническая ошибка RPC — в `TournamentChatAccessException`. ChatService преобразует ожидаемые бизнес-результаты в контролируемые ответы Hub/HTTP и не раскрывает детали внутренних исключений клиенту.

### RabbitMQ и Outbox

Для асинхронной интеграции Main API использует Outbox: бизнес-изменение и событие записываются в одной транзакции PostgreSQL. Отдельный publisher отправляет событие в RabbitMQ; NotificationService обрабатывает его независимо. Повторная доставка возможна, поэтому обработчики событий должны проектироваться с учётом идемпотентности. Конкретные retry/dead-letter/replay и расширенные failure scenarios остаются в backlog.

## Надёжность и обработка ошибок

- **Транзакционные бизнес-изменения:** состояние и Outbox event должны фиксироваться атомарно в БД владельца данных.
- **Идемпотентность:** повтор сетевого запроса не должен создавать повторный бизнес-эффект; для сообщений это обеспечивается уникальным ключом в MongoDB.
- **Конкурентность:** проверка «сначала прочитать, затем вставить» сама по себе не защищает от гонки; окончательный инвариант обеспечивается уникальным индексом хранилища.
- **Cancellation:** `CancellationToken` прокидывается по стеку; caller cancellation не должна маскироваться под обычную инфраструктурную ошибку.
- **Временная недоступность:** недоступность Main API при проверке доступа не должна трактоваться как разрешение; активные подписки не удаляются только из-за временной ошибки проверки.
- **Persist before broadcast:** сначала сообщение фиксируется в MongoDB, затем отправляется через SignalR. При сбое broadcast сообщение остаётся в истории и доступно для повторной синхронизации.
- **Ошибки API:** Main API использует централизованную обработку исключений и ProblemDetails; ожидаемые validation/domain/conflict/not-found/authentication/authorization ошибки преобразуются в соответствующие HTTP статусы.

Доменные договорённости Main API:
- ошибка валидации/некорректный domain input → 400;
- операция не разрешена для текущего состояния → 409;
- ресурс не найден → 404;
- неаутентифицированный запрос → 401;
- аутентифицированный пользователь без права доступа → 403;
- временная инфраструктурная недоступность → контролируемый 5xx/503 в зависимости от контракта endpoint.

## Локальная инфраструктура

Локальная разработка использует Docker Compose. Compose project name — `sportstournamentplatform`; сохранять его при запуске, чтобы избежать конфликтов имён контейнеров и сетей.

| Компонент | Container | Host endpoint | Назначение |
|---|---|---|---|
| PostgreSQL 18 | `sports-tournament-postgres` | `127.0.0.1:5433` | Main API и отдельные service databases |
| Redis 8 | `sports-tournament-redis` | `127.0.0.1:6379` | Distributed cache |
| RabbitMQ 4-management | `sports-tournament-rabbitmq` | `127.0.0.1:5672`, management `http://localhost:15672` | Broker и управление очередями |
| MongoDB 8 | `sports-tournament-mongodb` | `127.0.0.1:27017` | ChatService persistence |
| Keycloak 26.8.1 | `sports-tournament-keycloak` | `http://localhost:8080` | OIDC provider для локальной аутентификации |

Известные базы данных:
- `sports_tournament` — Main API;
- `sports_tournament_chat` — ChatService;
- `sport_tournaments_notification_service` — NotificationService;
- `keycloak` — Keycloak;
- `sports_tournament_integration_tests` — отдельная БД IntegrationTests.

Порты приложений следует проверять по текущим `launchSettings.json`. В локальной конфигурации ранее использовались Main API HTTPS `https://localhost:7166` и ChatService HTTPS `https://localhost:7060`; значения могут меняться при настройке профилей запуска.

## Конфигурация и секреты

- `.env` исключён из Git и используется для локальной инфраструктуры.
- Секреты приложения (включая Keycloak client secret), пароли, access tokens и production connection strings не должны попадать в исходники, README, логи или commits.
- Для локальных настроек приложений использовать User Secrets и/или environment variables в соответствии с composition root конкретного проекта.
- `SPORTS_TOURNAMENT_TEST_CONNECTION` должна указывать на `sports_tournament_integration_tests`, а не на основную `sports_tournament`.
- Изменение bootstrap environment variables PostgreSQL не меняет автоматически роли и пароли в уже инициализированном volume.
- Локальный Keycloak Development использует HTTP/start-dev; это не production-конфигурация. Production требует TLS, корректного hostname/proxy, отдельной конфигурации БД и защищённого хранения секретов.

## Сборка и тестирование

Из корня репозитория:

```powershell
# Restore
dotnet restore .\SportTournamentsPlatform.sln

# Build
dotnet build .\SportTournamentsPlatform.sln

# Release build
dotnet build .\SportTournamentsPlatform.sln --configuration Release

# Unit tests
dotnet test .\tests\SportTournaments.UnitTests\SportTournaments.UnitTests.csproj

# Integration tests
dotnet test .\tests\SportTournaments.IntegrationTests\SportTournaments.IntegrationTests.csproj
```

Пути к solution и test projects сверять с фактической структурой checkout. Для IntegrationTests нужна отдельная PostgreSQL database через `SPORTS_TOURNAMENT_TEST_CONNECTION`; не направлять эту переменную на основную `sports_tournament`. Для ChatService могут понадобиться запущенные MongoDB/Keycloak и соответствующие User Secrets.

### Подтверждённые группы тестов текущего этапа

Пользователь подтвердил зелёный результат следующих групп после соответствующих изменений:

- `ChatHubTests` — idempotent send, повторное использование ключа, конфликт содержимого, конкурентная отправка и интеграция combined access RPC;
- `ChatMessagesControllerTests` — проверка доступа к history endpoints через combined RPC, ошибки и cancellation;
- `TournamentGrpcServiceTests` — Main API обработка `CheckTournamentChatAccess` и его результатов;
- `TournamentChatAccessServiceTests` — маппинг статусов, отправляемые request fields, валидация входных данных, некорректные ответы, gRPC Unavailable и cancellation;
- ранее обновлённые тесты `TournamentChatConnectionTracker` и `TournamentChatAccessRevocationChecker` — регистрация/очистка активных подписок и периодический отзыв доступа.

Также пользователь вручную подтвердил MongoDB/SignalR сценарии идемпотентности с двумя ChatClient connections. Это не следует интерпретировать как подтверждение полного повторного запуска всей solution, полного Release build или CI в рамках сессии 29 декабря: такие запуски отдельно не подтверждены.

## Текущий статус и roadmap

### Этап 1. Безопасность и идентификация — закрыт

- [x] Keycloak Realm, clients, audience и пользовательский JWT для Main API/ChatService.
- [x] `UserIdentity` (`Issuer + Subject`) и локальный `User` mapping.
- [x] Main API `ICurrentUserService` и first-login provisioning.
- [x] Аутентифицированная identity пользователя в ChatHub и HTTP history API.
- [x] User-aware authorization для Join, Send и чтения истории.
- [x] Service-to-service authentication для gRPC и policy `ChatServiceOnly`.
- [x] Проверка membership/access по бизнес-связям турнира.
- [x] Реестр активных SignalR-подписок и периодический access revocation.
- [x] Unit/integration tests и ручная проверка основных authorization сценариев.

### Этап 2. Надёжность чата и межсервисного взаимодействия — закрыт в MVP-scope

- [x] `ClientMessageId` в контракте отправки и MongoDB document.
- [x] Backfill старых сообщений без `ClientMessageId`.
- [x] Уникальный compound index `(TournamentId, SenderUserId, ClientMessageId)`.
- [x] Идемпотентная запись: повтор с тем же ключом и текстом возвращает исходный документ.
- [x] Конфликт при повторном ключе с другим текстом.
- [x] Устойчивость к конкурирующим одинаковым запросам на уровне unique index.
- [x] Повторная выдача исходного результата при повторе запроса после неопределённого acknowledgement.
- [x] Combined gRPC RPC `CheckTournamentChatAccess` и его интеграция в ChatHub и HTTP history controller.
- [x] Unit/integration tests для нового контракта и его обработки в ChatService.

Закрытие этапа означает выполнение выбранного MVP-scope, а не завершение всего production hardening ChatService/Keycloak. Развитие этих компонентов временно остановлено; оставшиеся задачи сохранены ниже.

### Этап 3. Бизнес-функциональность турниров — следующий активный этап

Предварительный scope:

1. **Match entity и связи.** Спроектировать матч и его связь с Tournament и Team; определить инварианты принадлежности матча турниру.
2. **Round Robin fixture generation.** Генерация расписания в один круг для подтверждённых команд. До реализации определить правила для нечётного/чётного количества команд, bye round, запрета повторных пар и стабильности генерации.
3. **Match lifecycle.** Определить состояния матча и допустимые переходы, включая планирование, проведение, завершение и возможную отмену/перенос.
4. **Результаты матчей.** Запись счёта, правила изменения результата и права пользователя на его изменение.
5. **Arena catalog CRUD.** Модель арены и базовые операции создания/чтения/изменения/удаления с валидацией.
6. **Связь Match/Tournament с Arena.** Определить назначение арены и возможную проверку доступности/расписания.
7. **Manager-to-team cardinality.** Пересмотреть текущее ограничение один менеджер ↔ одна команда и решить, нужно ли его расширять.

Рабочий порядок: доменная модель и инварианты → Application use cases → persistence/EF configuration/migrations → API contracts/endpoints → unit/integration tests. До изменения кода следует изучить актуальные Domain entities, EF configurations, Application patterns и текущую схему PostgreSQL.

### Этап 4. Production readiness — выбранный scope

Сохранён ранее согласованный ограниченный scope:
- Health Checks PostgreSQL/MongoDB/Redis/RabbitMQ, liveness/readiness;
- OpenTelemetry: tracing, metrics и correlation IDs;
- Rate Limiting для API и Hub;
- IntegrationTests в GitHub Actions с PostgreSQL/MongoDB services;
- production-oriented Dockerfiles и Compose profile для backend services;
- production secrets management и database backup/restore.

Architecture dependency tests и load tests пока не входят в выбранный scope и остаются в общем backlog.

## Backlog

### ChatService и MongoDB

- [ ] MongoDB repository integration tests: реальные insert, unique index, duplicate-key race, conflict path, legacy backfill и повторный запуск index initializer.
- [ ] После появления React/TypeScript клиента повторить сценарии обычной отправки, retry с тем же `ClientMessageId`, conflict, concurrent retry и неопределённого исхода.
- [ ] Проверить дедупликацию realtime `ReceiveMessage` и взаимодействие realtime delivery с history synchronization в TypeScript клиенте.
- [ ] Решить, нужно ли сохранять cursor `ChatMessageSynchronizer` между перезапусками клиента.
- [ ] Автоматизировать полный cross-process E2E: Main API + ChatService + PostgreSQL + MongoDB + Keycloak.
- [ ] Проверить recovery при успешном MongoDB persist и неуспешном SignalR broadcast.
- [ ] При горизонтальном масштабировании ChatService заменить предположение об одном процессе для `TournamentChatConnectionTracker` на распределённую координацию и рассмотреть SignalR backplane.
- [ ] Оценить bounded concurrency и event-driven revocation для `TournamentChatAccessRevocationChecker` при росте количества подписок/экземпляров.
- [ ] Добавить согласованный rate limiting для SendMessage и history API.
- [ ] Добавить метрики persistence latency, duplicate retry, idempotency conflict, broadcast failure, gRPC dependency failures, revocation delay и размера активных подписок.
- [ ] После проверки всех вызывающих сторон решить судьбу старых RPC `ResolveUserIdentity`, `CheckTournamentExists` и `CheckTournamentUserAccess`; сейчас последний остаётся нужен revocation checker.

### Keycloak и service-to-service authentication

- [ ] Усилить `KeycloakServiceAccessTokenProvider`: конкурентное обновление токена, single-flight/lock, refresh с запасом до exp, корректное восстановление после ошибки token endpoint.
- [ ] Проверить cancellation: отмена одного gRPC-вызова не должна ломать общий refresh, нужный параллельным вызовам; shutdown приложения должен корректно завершать работу.
- [ ] Добавить тесты token provider на expiry/refresh skew, параллельные запросы, transient failure, повтор после ошибки и cancellation.
- [ ] Задокументировать и проверить безопасную ротацию client secret `sports-tournament-chat-service`.
- [ ] Production hardening Keycloak: отказаться от `start-dev` и HTTP, настроить TLS, hostname/proxy, production DB и secret management.
- [ ] Определить требования к `email_verified`, синхронизацию локальных Email/DisplayName и реакцию на отключение/удаление пользователя в Keycloak.
- [ ] Провести endpoint-by-endpoint audit authentication/authorization policies Main API и внутренних gRPC endpoints.

### Общий backend backlog

- [ ] NotificationService: retry, dead-letter, replay, idempotency и failure tests.
- [ ] Outbox: сценарии недоступности RabbitMQ, replay, stuck messages и восстановление publisher.
- [ ] Автоматическая `.proto` compatibility check в CI.
- [ ] REST API versioning и compatibility policy.
- [ ] Architecture dependency tests для границ слоёв.
- [ ] Load tests для Main API, gRPC, SignalR и history API.
- [ ] Concurrent team registration tests: capacity, waitlist consistency, транзакции и конкуренция.
- [ ] Centralized error handling и correlation ID propagation между сервисами.
- [ ] Business metrics по турнирам, регистрациям, сообщениям, ошибкам и processing latency.
- [ ] Production secrets management, database backup/restore и production-oriented Dockerfiles.

Backlog не означает, что все пункты необходимо выполнить до начала frontend. Приоритет и последовательность будут определяться общим roadmap и реальными требованиями этапов.

## Документация проекта

Рекомендуемая структура документации в репозитории:

- `README.md` — краткий entry point: архитектура, запуск, тестирование, статус и roadmap.
- `docs/ARCHITECTURE.md` — подробные архитектурные решения, security boundaries, ownership, ограничения и технический backlog. При изменении архитектуры синхронизировать с README и handoff.
- `docs/SportsTournamentPlatform_Handoff_2026-12-29.md` — детальная фиксация состояния на конец рабочей сессии 29 декабря: сделанные изменения, причины решений, проверки, backlog и следующий шаг.
- `docs/SportsTournamentPlatform_Backend_Theory_2026-12-29.md` — 26 теоретических тем по реализованной функциональности этапа 2.
- Postman collection и local environment — вспомогательные артефакты для ручной проверки. Environment должен содержать только несекретные локальные значения; OAuth tokens и secrets не должны экспортироваться в репозиторий.

Если handoff/theory файлы хранятся в другом каталоге, поправить ссылки на фактическое расположение перед commit.

## Архитектурные принципы и рабочие договорённости

- **Владение данными:** каждый сервис является владельцем своих данных; межсервисные операции выполняются через явные контракты.
- **Domain-first:** бизнес-инварианты размещаются в Domain/Application, а не в контроллерах, Hub или EF configurations.
- **Явные security boundaries:** JWT authentication, service authentication и business authorization — разные проверки.
- **Не доверять клиентскому identity:** пользователь определяется по проверенному principal и server-side identity mapping; нельзя принимать `UserId`/sender display name от клиента как достоверные.
- **Persist before broadcast:** сначала устойчивая запись, затем realtime delivery; потерянное уведомление восстанавливается через историю.
- **Идемпотентность через storage invariant:** уникальный индекс защищает от гонки лучше, чем предварительный `Find` без atomic constraint.
- **Cancellation propagation:** отмена caller operation должна корректно доходить до database/network calls и не маскироваться под обычную ошибку.
- **DI lifetimes:** singleton не должен захватывать scoped dependency; фоновые операции создают scope через `IServiceScopeFactory`, когда им нужен scoped service.
- **Индексы по запросам и инвариантам:** не добавлять индексы «на всякий случай»; учитывать реальные query patterns, uniqueness и план выполнения.
- **Без лишней абстракции:** вводить интерфейсы и общие механизмы, когда они обозначают реальную границу ответственности или упрощают тестирование.
- **Небольшие вертикальные шаги:** назначение и trade-offs → точечное изменение → подходящие тесты → фиксация.
- **Точность статусов:** не считать build, тесты, миграцию, ручную проверку, commit или push выполненными без фактического подтверждения.

Пользователь использует Visual Studio Git UI и предпочитает LINQ Method Syntax. Domain entities и EF Core configurations хранятся отдельно. Приоритет проекта — backend, архитектура, доменные правила, надёжность и тестирование.
