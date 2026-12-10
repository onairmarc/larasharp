using System.Reflection;

namespace Laravel.Tests.TestSupport;

public static class MigrationSignatureTypes
{
    public static IEnumerable<Type> Expand(Type type)
    {
        yield return type;

        if (type.HasElementType && type.GetElementType() is { } element)
        {
            foreach (var nested in Expand(element))
                yield return nested;
        }

        foreach (var argument in type.GetGenericArguments())
        {
            foreach (var nested in Expand(argument))
                yield return nested;
        }
    }

    public static IEnumerable<Type> PublicSignatures(Type type)
    {
        if (type.BaseType is { } baseType)
            yield return baseType;

        foreach (var implemented in type.GetInterfaces())
            yield return implemented;

        foreach (var attribute in type.GetCustomAttributesData())
            yield return attribute.AttributeType;

        foreach (var parameter in type.GetGenericArguments().SelectMany(argument => argument.GetGenericParameterConstraints()))
            yield return parameter;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var method in type.GetMethods(flags).Cast<MethodBase>().Concat(type.GetConstructors(flags)))
        {
            foreach (var attribute in method.GetCustomAttributesData())
                yield return attribute.AttributeType;

            if (method is MethodInfo info)
            {
                yield return info.ReturnType;

                foreach (var attribute in info.ReturnParameter.GetCustomAttributesData())
                    yield return attribute.AttributeType;
            }

            foreach (var parameter in method.GetParameters())
            {
                yield return parameter.ParameterType;

                foreach (var attribute in parameter.GetCustomAttributesData())
                    yield return attribute.AttributeType;
            }

            foreach (var constraint in method.GetGenericArguments().SelectMany(argument => argument.GetGenericParameterConstraints()))
                yield return constraint;
        }

        foreach (var property in type.GetProperties(flags))
        {
            yield return property.PropertyType;

            foreach (var attribute in property.GetCustomAttributesData())
                yield return attribute.AttributeType;

            foreach (var parameter in property.GetIndexParameters())
                yield return parameter.ParameterType;
        }

        foreach (var field in type.GetFields(flags))
        {
            yield return field.FieldType;

            foreach (var attribute in field.GetCustomAttributesData())
                yield return attribute.AttributeType;
        }

        foreach (var eventInfo in type.GetEvents(flags))
        {
            if (eventInfo.EventHandlerType is { } handler)
                yield return handler;

            foreach (var attribute in eventInfo.GetCustomAttributesData())
                yield return attribute.AttributeType;
        }
    }
}
