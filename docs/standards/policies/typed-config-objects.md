# Typed config objects

Read configuration once when constructing a typed configuration object, and let consumers read its properties.

A property list exposes the configuration contract as data; one-line getter methods that repeatedly query a settings bag obscure it.

**Rules:**

- Assign each typed property from one configuration read at construction or binding.
- Obtain configuration objects through dependency injection.
- Do not wrap individual settings lookups in getter methods.
- Add methods only when they perform work such as deriving or formatting a value.
- Use typed accessors and property types that reflect the values.

**Example:** Inject `RouteOptions` and read its `Timeout` property instead of calling a method that fetches the same string-keyed setting on each invocation.

> Severity for plan review: **BLOCK**.
