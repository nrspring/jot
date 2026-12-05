using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Validation
{
    public class Validator<rootType>(rootType fieldobject)
    {
        public List<ValidatorError> ValidatorErrors { get; set; } = [];
        public rootType FieldObject { get; set; } = fieldobject;

        public ValidatorItem<rootType, fieldType> ValidateField<fieldType>(string propertyName)
        {
            var returnResponse = new ValidatorItem<rootType, fieldType>()
            {
                ParentValidator = this,
                FieldName = propertyName,
                CanContinue = true,
                FieldValue = default,
                FieldDescription = propertyName
            };

            if (FieldObject is ExpandoObject)
            {
                if (((IDictionary<string, Object>)FieldObject).ContainsKey(propertyName))
                {
                    returnResponse.FieldValue = (fieldType)((IDictionary<string, Object>)FieldObject)[propertyName];
                    return returnResponse;
                }
            }

            if (FieldObject is IDynamicValidation validation)
            {
                returnResponse.FieldValue = (fieldType)validation.GetPropertyValue(propertyName);
                return returnResponse;
            }

            if (FieldObject is not null)
            {
                var property = FieldObject.GetType().GetProperty(propertyName);
                if (property is not null && property.GetValue(FieldObject, null) != null)
                {
                    returnResponse.FieldValue = (fieldType?)property.GetValue(FieldObject, null);
                }
            }

            return returnResponse;
        }

        public ValidatorItem<rootType, fieldType> ValidateField<fieldType>(Expression<Func<rootType, fieldType>> propertyName)
        {
            var propertyReference = propertyName.Body as MemberExpression ?? throw new ArgumentException("propertyName must be a property reference");
            string fieldName = propertyReference.Member.Name;

            var returnResponse = new ValidatorItem<rootType, fieldType>()
            {
                ParentValidator = this,
                FieldName = fieldName,
                CanContinue = true,
                FieldValue = default,
                FieldDescription = fieldName
            };

            if (FieldObject is not null)
            {
                var property = FieldObject.GetType().GetProperty(fieldName);
                if (property is not null && property.GetValue(FieldObject, null) != null)
                {
                    returnResponse.FieldValue = (fieldType?)property.GetValue(FieldObject, null);
                }
            }

            return returnResponse;
        }
    }
}