# PedidoSystem

API de gerenciamento de pedidos com processamento assíncrono via RabbitMQ. O projeto foi construído com foco educacional para demonstrar na prática os conceitos de Clean Architecture, CQRS, Rich Domain Model e mensageria com filas, exchanges, DLQ e retry com backoff exponencial.

---

## Tecnologias

- .NET 10 / ASP.NET Core
- Entity Framework Core + SQL Server
- RabbitMQ (via RabbitMQ.Client)
- MediatR
- Polly v8
- Scalar (documentação OpenAPI)

---

## Como rodar

### Pré-requisitos

- .NET 10 SDK
- SQL Server local com autenticação Windows habilitada
- RabbitMQ rodando localmente na porta 5672 (usuário e senha `guest`)

### Subindo o RabbitMQ com Docker

```bash
docker run -d --hostname rabbitmq --name rabbitmq \
  -p 5672:5672 -p 15672:15672 \
  rabbitmq:3-management
```

Acesse a interface de gerenciamento em `http://localhost:15672` (guest/guest).

### Aplicando as migrations

```bash
cd PedidoSystem.API
dotnet ef database update --project PedidoSystem.Infrastructure --startup-project PedidoSystem.API
```

### Rodando a API

Abra a solution no Visual Studio e pressione F5. O browser abrirá automaticamente em `/scalar/v1`.

A connection string padrão usa autenticação Windows:

```json
"ConnectionStrings": {
  "Default": "Server=localhost;Database=PedidoDb;Integrated Security=True;TrustServerCertificate=True;"
}
```

---

## Arquitetura

O projeto segue **Clean Architecture**, organizado em quatro camadas com dependências que sempre apontam para dentro — do mais externo para o mais interno.

```
PedidoSystem.API          ← mais externo: entrada HTTP, controllers
PedidoSystem.Application  ← casos de uso, contratos (interfaces)
PedidoSystem.Domain       ← entidades, regras de negócio, exceções
PedidoSystem.Infrastructure ← banco, RabbitMQ, implementações dos contratos
```

### Responsabilidade de cada projeto

#### PedidoSystem.Domain
O núcleo da aplicação. Não depende de nenhum outro projeto.

- `Entities/Pedido.cs` — entidade principal com comportamento de domínio
- `Entities/PedidoItem.cs` — item do pedido com validações próprias
- `Enums/StatusPedido.cs` — ciclo de vida do pedido: `Criado → Processando → Enviado / Cancelado`
- `Exceptions/DomainException.cs` — exceção específica para violações de regra de negócio

#### PedidoSystem.Application
Orquestra os casos de uso. Depende apenas do Domain.

- `Commands/` — `CriarPedidoCommand` e seu handler: persiste o pedido e publica o evento
- `Queries/` — `BuscarPedidoPorIdQuery` e seu handler: consulta via read repository
- `Interfaces/` — contratos de repositório e de mensageria que a Infrastructure implementa
- `DTOs/` — objetos de transferência de dados (entrada e saída da API)
- `Events/` — `PedidoCriadoEvent`: contrato do evento publicado no RabbitMQ
- `Extensions/` — registro do MediatR no DI

#### PedidoSystem.Infrastructure
Implementa os contratos definidos na Application. Depende de Domain e Application.

- `Repository/PedidoRepository.cs` — escrita no banco com tracking do EF
- `Repository/PedidoReadRepository.cs` — leitura com `AsNoTracking()` e projeção para DTO
- `Repository/AppDbContext.cs` — contexto do Entity Framework
- `Messaging/RabbitMqSetup.cs` — declara toda a topologia (exchanges, filas, bindings) na inicialização
- `Messaging/RabbitMqPublisher.cs` — publica eventos na exchange
- `Messaging/PedidoConsumer.cs` — `BackgroundService` que consome a fila e processa os pedidos
- `Extensions/InfrastructureExtensions.cs` — registro de todos os serviços de infraestrutura no DI

#### PedidoSystem.API
Ponto de entrada HTTP. Depende de Application e Infrastructure apenas para o DI.

- `Controllers/PedidosController.cs` — endpoints REST
- `Program.cs` — composição da aplicação (DI, middlewares, OpenAPI/Scalar)

---

## Design Patterns

### Rich Domain Model

A entidade `Pedido` não é um simples saco de dados. Ela encapsula estado e comportamento, e protege suas próprias invariantes — nenhuma camada externa altera o status diretamente.

```csharp
// Construção só via factory — garante que o pedido nasce válido
var pedido = Pedido.Criar(clienteEmail, itens);

// Transições de estado são métodos com regras internas
pedido.IniciarProcessamento(); // só funciona se Status == Criado
pedido.MarcarComoEnviado();    // só funciona se Status == Processando
pedido.Cancelar();             // lança DomainException se já foi Enviado
```

Todas as propriedades têm `private set`, o `Id` é gerado dentro da entidade, e o `ValorTotal` é calculado automaticamente a partir dos itens. Isso garante que o objeto nunca existe em estado inválido.

`PedidoItem` também tem suas próprias validações no construtor — `Quantidade <= 0` lança `DomainException` antes do item ser criado.

### CQRS

Separação explícita entre operações de escrita (Commands) e leitura (Queries), implementada com **MediatR**.

**Lado da escrita — Command:**

```
POST /api/pedidos
  → CriarPedidoCommand (MediatR)
    → CriarPedidoCommandHandler
      → IPedidoRepository.AdicionarAsync()  ← entidade rastreada pelo EF
      → IMessagePublisher.PublicarAsync()   ← publica evento no RabbitMQ
      ← retorna Guid do pedido criado
```

**Lado da leitura — Query:**

```
GET /api/pedidos/{id}
  → BuscarPedidoPorIdQuery (MediatR)
    → BuscarPedidoPorIdQueryHandler
      → IPedidoReadRepository.BuscarPorIdAsync()  ← AsNoTracking + projeção para DTO
      ← retorna PedidoDto (sem expor a entidade)
```

A separação dos repositórios reforça o CQRS na infraestrutura:

| Repositório | Retorna | Tracking | Usado por |
|---|---|---|---|
| `PedidoRepository` | `Pedido` (entidade) | Sim | Commands |
| `PedidoReadRepository` | `PedidoDto` | Não (`AsNoTracking`) | Queries |

---

## Mensageria

### Topologia

Toda a infraestrutura do RabbitMQ é declarada uma única vez em `RabbitMqSetup.cs` na inicialização da aplicação. O diagrama abaixo mostra o fluxo completo de uma mensagem:

```
[Publisher]
    |
    | routingKey: "pedido.criado"
    v
[ pedido.exchange ]  (Direct Exchange, durable)
    |
    | binding: "pedido.criado"
    v
[ pedido.criados ]  (Fila principal, durable)
    |
    |-- Sucesso --> ACK → mensagem removida da fila
    |
    |-- Falha permanente --> NACK (requeue: false)
    |       |
    |       | x-dead-letter-exchange + x-dead-letter-routing-key: "pedido.falha"
    |       v
    |   [ pedido.dlx.exchange ]  (Dead Letter Exchange, Direct, durable)
    |       |
    |       | binding: "pedido.falha"
    |       v
    |   [ pedido.dlq ]  (Dead Letter Queue, durable)
    |
    |-- Erro transiente --> Polly retry (1s → 2s → 4s) → se esgotar: NACK → DLQ
```

### Exchanges

| Exchange | Tipo | Função |
|---|---|---|
| `pedido.exchange` | Direct | Exchange principal — roteia mensagens para a fila de processamento |
| `pedido.dlx.exchange` | Direct | Dead Letter Exchange — recebe mensagens rejeitadas pela fila principal |

O tipo **Direct** foi escolhido porque o roteamento é por correspondência exata da `routingKey`, sem necessidade de padrões ou broadcast.

### Filas

| Fila | Função |
|---|---|
| `pedido.criados` | Fila principal. Configurada com `x-dead-letter-exchange` apontando para `pedido.dlx.exchange` |
| `pedido.dlq` | Dead Letter Queue. Recebe mensagens que falharam definitivamente para auditoria e replay manual |

### Publisher Confirms

O canal RabbitMQ é criado com `publisherConfirmationsEnabled: true`, garantindo que o broker confirmou o recebimento da mensagem antes do `PublicarAsync` retornar.

### Consumer e ACK manual

O consumer usa `autoAck: false` — a mensagem só é removida da fila após o processamento confirmar sucesso com `BasicAckAsync`. Isso garante que nenhuma mensagem se perde se a aplicação cair durante o processamento.

O `prefetchCount: 1` limita a entrega a uma mensagem por vez, evitando que múltiplas mensagens concorram no mesmo consumer.

### Retry com Backoff Exponencial (Polly)

Para erros **transientes** — banco de dados indisponível, timeout de rede, serviço externo fora do ar — o consumer não faz NACK imediato. Em vez disso, o **Polly** intercepta o erro e tenta novamente com intervalos crescentes:

```
Tentativa 1 falha → aguarda 1s
Tentativa 2 falha → aguarda 2s
Tentativa 3 falha → aguarda 4s
Todas falharam   → NACK requeue:false → DLQ
```

Sem esse mecanismo, o `requeue: true` imediato causaria um **retry storm** — centenas de tentativas por segundo martelando um banco já sobrecarregado, agravando o problema.

`DomainException` e `JsonException` são **excluídas** da política de retry porque representam falhas permanentes — repetir não resolveria. Elas vão direto para a DLQ.

```csharp
ShouldHandle = new PredicateBuilder()
    .Handle<Exception>(ex => ex is not DomainException and not JsonException)
```

### Cenários de processamento

| Situação | Resultado |
|---|---|
| Processamento bem-sucedido | `BasicAckAsync` — mensagem removida da fila |
| JSON malformado | `BasicNackAsync` requeue:false → DLQ |
| Regra de negócio violada | `BasicNackAsync` requeue:false → DLQ (pedido cancelado no banco) |
| Erro transiente (banco/rede) | Polly retry 3x → se persistir: `BasicNackAsync` → DLQ |

---

## Endpoints

### POST /api/pedidos — Criar pedido

#### Sucesso — pedido processado normalmente

```json
{
  "clienteEmail": "joao@email.com",
  "itens": [
    { "nomeProduto": "Teclado Mecânico", "quantidade": 1, "precoUnitario": 350.00 },
    { "nomeProduto": "Mouse Gamer", "quantidade": 2, "precoUnitario": 150.00 }
  ]
}
```

Resposta: `201 Created`
```json
{ "id": "d4e5f6a7-..." }
```
O pedido percorre o ciclo completo: `Criado → Processando → Enviado`. A mensagem recebe ACK e sai da fila.

---

#### Falha — valor acima de R$ 10.000 (análise manual)

```json
{
  "clienteEmail": "vip@email.com",
  "itens": [
    { "nomeProduto": "Notebook Pro", "quantidade": 1, "precoUnitario": 12000.00 }
  ]
}
```

Resposta: `201 Created`

O pedido é criado e aceito pela API, mas o consumer lança `DomainException` durante o processamento, cancela o pedido no banco (`Cancelado`) e envia a mensagem para a DLQ. O 201 é correto — o pedido existe, mas requer revisão manual.

---

#### Falha — item sem estoque

```json
{
  "clienteEmail": "cliente@email.com",
  "itens": [
    { "nomeProduto": "Produto SEM_ESTOQUE", "quantidade": 1, "precoUnitario": 99.00 }
  ]
}
```

Resposta: `201 Created`

Mesmo comportamento do caso anterior — `DomainException` no consumer, pedido cancelado, mensagem vai para DLQ.

---

### GET /api/pedidos/{id} — Buscar pedido

```
GET /api/pedidos/d4e5f6a7-0000-0000-0000-000000000000
```

Resposta `200 OK`:
```json
{
  "id": "d4e5f6a7-0000-0000-0000-000000000000",
  "clienteEmail": "joao@email.com",
  "valorTotal": 650.00,
  "status": "Enviado",
  "criadoEm": "2026-06-13T17:00:00Z"
}
```

Resposta `404 Not Found` se o pedido não existir.
