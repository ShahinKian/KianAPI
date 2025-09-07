using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain.Dtos;

public class SelectListItemModel
{
    public SelectListItemModel()
    {
        Selected = false;
    }

    public string Value { get; set; }
    public string Label { get; set; }
    public bool Selected { get; set; }
}
