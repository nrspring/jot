using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Mvvm.Models
{
    public class PageFactoryItemGenerator
    {
        public required string Title { get; set; }
        public required string ShortTitle { get; set; }
        public required string Name { get; set; }

        /// <summary>The menu section this page belongs to. Pages with no group sit above the sections.</summary>
        public string? Group { get; set; }

        /// <summary>False for a page that is shown in the menu but reached some other way, so the menu item can't be clicked.</summary>
        public bool IsNavigable { get; set; } = true;

        public required Func<PageFactoryItem> FactoryFunction { get; set; }
    }
}
