using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Kian.Core.Extentions;

public static class PaginationExtensions
{
    public static void AddPaginationHeader<T>(this HttpResponse response, PagedList<T> pagedList)
    {
        var paginationHeader = new
        {
            pagedList.TotalCount,
            pagedList.PageNumber,
            pagedList.PageSize,
            pagedList.TotalPages,
            pagedList.HasNext,
            pagedList.HasPrevious
        };

        response.Headers.Append("Pagination", JsonSerializer.Serialize(paginationHeader));
        response.Headers.Append("Access-Control-Expose-Headers", "Pagination"); 
    }
}
