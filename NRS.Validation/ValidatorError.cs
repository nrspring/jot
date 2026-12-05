using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Validation
{
    public class ValidatorError
    {
        public required string Field { get; set; }
        public required string Message { get; set; }
    }
}
