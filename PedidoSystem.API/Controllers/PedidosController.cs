using MediatR;
using Microsoft.AspNetCore.Mvc;
using PedidoSystem.Application.Commands;
using PedidoSystem.Application.Queries;

namespace PedidoSystem.API.Controllers
{
    [ApiController]
    [Route("api/pedidos")]
    public class PedidosController(IMediator mediator) : ControllerBase
    {

        [HttpPost]
        public async Task<IActionResult> CriarPedido([FromBody] CriarPedidoCommand command, CancellationToken cancellationToken)
        {
            var pedidoId = await mediator.Send(command, cancellationToken);
            return CreatedAtAction(nameof(BuscarPedido), new { id = pedidoId }, new { id = pedidoId });
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> BuscarPedido(Guid id, CancellationToken cancellationToken)
        {
            var pedido = await mediator.Send(new BuscarPedidoPorIdQuery(id), cancellationToken);
            return pedido is null ? NotFound() : Ok(pedido);
        }
    }
}
