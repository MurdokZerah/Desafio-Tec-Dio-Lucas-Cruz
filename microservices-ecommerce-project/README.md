# Microservices E-commerce (Async Saga + RabbitMQ)

Arquitetura em .NET para **Inventário**, **Vendas**, **Auth** e **Gateway** com coreografia assíncrona usando RabbitMQ.

## Fluxo (coreografado)
1. **Sales** publica `orders.requested` com itens.
2. **Inventory** consome, verifica disponibilidade e publica:
   - `stock.reserved` (quando há estoque) **ou**
   - `stock.rejected` (quando não há).
3. **Sales** consome:
   - `stock.reserved` → confirma pedido, publica `orders.completed`.
   - `stock.rejected` → rejeita pedido.
4. **Inventory** consome `orders.completed` e **abatê** estoque.
5. JWT em todos os serviços; Gateway com YARP.

## Subir com Docker
```bash
docker compose up --build
```
RabbitMQ Management em `http://localhost:15672` (guest/guest).
Gateway em `http://localhost:8080`.

## Endpoints via Gateway
- `POST /auth/login` → JWT
- `POST /inventory/api/products` (admin)
- `GET  /inventory/api/products`
- `POST /sales/api/orders` (seller)
- `GET  /sales/api/orders/{id}`

> Para testes rápidos, gere 2 tokens: um `admin` para cadastrar produtos e um `seller` para criar pedidos.
