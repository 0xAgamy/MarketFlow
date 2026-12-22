using MarketFlow.Api.RequestHelpers;
using MarketFlow.Application.Interfaces;
using MarketFlow.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace MarketFlow.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class BaseApiController : ControllerBase
{

    protected async Task<ActionResult> CreatePageResult<T>(IGenericRepository<T> repo,
        ISpecification<T> spec, int PageIndex, int PageSize) where T : BaseEntity
    {
        var items = await repo.ListAsync(spec);

        var count = await repo.CountAsync(spec);

        var pagination = new Pagination<T>(PageIndex, PageSize, count, items);
        return Ok(pagination);
    }
}
