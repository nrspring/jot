using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Validation
{
    public class Fingerprint<rootType>(rootType baseObject)
    {
        private rootType BaseObject = baseObject;
        private StringBuilder _fingerPrintValue = new StringBuilder();

        public string GetFingerprint()
        {
            return _fingerPrintValue.ToString();
        }

        public Fingerprint<rootType> AddField<fieldType>(Expression<Func<rootType, fieldType>> propertyName)
        {
            var propertyReference = propertyName.Body as MemberExpression ?? throw new ArgumentException("propertyName must be a property reference");
            string fieldName = propertyReference.Member.Name;

            if (propertyReference is not null && BaseObject is not null)
            {
                var property = BaseObject.GetType().GetProperty(fieldName);
                if (property is not null)
                {
                    _fingerPrintValue.Append(property.Name);
                    var value = property.GetValue(BaseObject, null);

                    if (value is not null)
                    {
                        _fingerPrintValue.Append(value.ToString());
                    }
                }
            }

            return this;
        }
    }
}
