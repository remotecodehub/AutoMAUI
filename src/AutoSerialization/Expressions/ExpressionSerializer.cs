using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Deterministic serializer, deserializer, and canonical formatter for <see cref="ExpressionNode"/> ASTs (Issue #11).
/// Preserves full round-trip fidelity for both structured AST JSON and canonical expression text
/// without using reflection or CLR runtime type identities.
/// </summary>
public static class ExpressionSerializer
{
    /// <summary>
    /// Formats an <see cref="ExpressionNode"/> into its canonical, deterministic textual representation.
    /// </summary>
    public static string FormatCanonical(ExpressionNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var sb = new StringBuilder();
        FormatNode(node, sb);
        return sb.ToString();
    }

    /// <summary>
    /// Serializes an <see cref="ExpressionNode"/> AST into a deterministic JSON string.
    /// </summary>
    public static string Serialize(ExpressionNode node, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(node);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = indented,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }))
        {
            WriteExpressionElement(writer, node);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Writes an <see cref="ExpressionNode"/> AST to the provided <see cref="Utf8JsonWriter"/>.
    /// </summary>
    public static void WriteExpressionElement(Utf8JsonWriter writer, ExpressionNode node)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);

        writer.WriteStartObject();

        switch (node)
        {
            case LiteralExpression literal:
                writer.WriteString("kind", "literal");
                writer.WriteString("type", literal.LiteralType.TypeId);
                WriteLiteralJsonValue(writer, "value", literal);
                break;

            case VariableReferenceExpression variableRef:
                writer.WriteString("kind", "variable");
                writer.WriteString("variableName", variableRef.VariableName);
                break;

            case NodeOutputReferenceExpression nodeOutRef:
                writer.WriteString("kind", "nodeOutput");
                writer.WriteString("nodeId", nodeOutRef.NodeId);
                writer.WriteString("outputName", nodeOutRef.OutputName);
                break;

            case PropertyAccessExpression propAccess:
                writer.WriteString("kind", "propertyAccess");
                writer.WritePropertyName("target");
                WriteExpressionElement(writer, propAccess.Target);
                writer.WriteString("propertyName", propAccess.PropertyName);
                break;

            case UnaryExpression unary:
                writer.WriteString("kind", "unary");
                writer.WriteString("operator", unary.Operator.ToSymbol());
                writer.WritePropertyName("operand");
                WriteExpressionElement(writer, unary.Operand);
                break;

            case BinaryExpression binary:
                writer.WriteString("kind", "binary");
                writer.WriteString("operator", binary.Operator.ToSymbol());
                writer.WritePropertyName("left");
                WriteExpressionElement(writer, binary.Left);
                writer.WritePropertyName("right");
                WriteExpressionElement(writer, binary.Right);
                break;

            case GroupExpression group:
                writer.WriteString("kind", "group");
                writer.WritePropertyName("expression");
                WriteExpressionElement(writer, group.InnerExpression);
                break;

            default:
                throw new InvalidOperationException($"Unsupported expression node type '{node.GetType().Name}'.");
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Deserializes an <see cref="ExpressionNode"/> AST from its JSON representation.
    /// Throws <see cref="JsonException"/> if the JSON is malformed or violates AST schema rules.
    /// </summary>
    public static ExpressionNode Deserialize(string json)
    {
        if (!TryDeserialize(json, out var expression, out var diagnostics) || expression is null)
        {
            string message = diagnostics.Count > 0
                ? string.Join(" ", diagnostics.Select(d => $"[{d.Code}] {d.Message}"))
                : "Invalid serialized expression JSON.";
            throw new JsonException(message);
        }

        return expression;
    }

    /// <summary>
    /// Attempts to deserialize an <see cref="ExpressionNode"/> AST from a JSON string, collecting structured diagnostics.
    /// </summary>
    public static bool TryDeserialize(
        string? json,
        out ExpressionNode? expression,
        out IReadOnlyList<PackageDiagnostic> diagnostics,
        string? targetPath = null)
    {
        var diagList = new List<PackageDiagnostic>();
        expression = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            diagList.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized expression JSON must not be null, empty, or whitespace.",
                DiagnosticSeverity.Error,
                targetPath));
            diagnostics = diagList;
            return false;
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = ExpressionParser.MaxNestingDepth + 8
            });
        }
        catch (JsonException ex)
        {
            diagList.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                $"Serialized expression JSON is not valid JSON: {ex.Message}",
                DiagnosticSeverity.Error,
                targetPath));
            diagnostics = diagList;
            return false;
        }

        using (doc)
        {
            expression = ReadExpressionElement(doc.RootElement, diagList, targetPath, depth: 0);
            diagnostics = diagList;
            return expression is not null && diagList.All(d => d.Severity != DiagnosticSeverity.Error);
        }
    }

    /// <summary>
    /// Validates a serialized expression JSON string and returns a <see cref="PackageValidationResult"/>.
    /// </summary>
    public static PackageValidationResult ValidateSerialized(string? json, string? targetPath = null)
    {
        TryDeserialize(json, out _, out var diagnostics, targetPath);
        return diagnostics.Count == 0
            ? PackageValidationResult.Success()
            : PackageValidationResult.Failure(diagnostics);
    }

    /// <summary>
    /// Reads an <see cref="ExpressionNode"/> from a <see cref="JsonElement"/> (either a structured AST object
    /// or a canonical expression string), recording any diagnostics.
    /// </summary>
    public static ExpressionNode? ReadExpressionElement(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath = null,
        int depth = 0)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (depth > ExpressionParser.MaxNestingDepth)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                $"Serialized expression nesting depth exceeds the maximum allowed limit of {ExpressionParser.MaxNestingDepth}.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            string? text = element.GetString();
            var parseResult = ExpressionParser.Parse(text, targetPath);
            if (!parseResult.IsValid)
            {
                diagnostics.AddRange(parseResult.Diagnostics);
                return null;
            }

            return parseResult.Expression;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                $"Serialized expression node must be a JSON object or expression string, but found '{element.ValueKind}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if (!element.TryGetProperty("kind", out var kindProp) || kindProp.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized expression object is missing a required string 'kind' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? kind = kindProp.GetString();
        return kind switch
        {
            "literal" => ReadLiteralNode(element, diagnostics, targetPath),
            "variable" or "variableReference" => ReadVariableNode(element, diagnostics, targetPath),
            "nodeOutput" or "nodeOutputReference" => ReadNodeOutputNode(element, diagnostics, targetPath),
            "propertyAccess" => ReadPropertyAccessNode(element, diagnostics, targetPath, depth),
            "unary" => ReadUnaryNode(element, diagnostics, targetPath, depth),
            "binary" => ReadBinaryNode(element, diagnostics, targetPath, depth),
            "group" => ReadGroupNode(element, diagnostics, targetPath, depth),
            _ => FailUnknownKind(kind, diagnostics, targetPath)
        };
    }

    private static ExpressionNode? FailUnknownKind(
        string? kind,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        diagnostics.Add(new PackageDiagnostic(
            ExpressionDiagnosticCodes.InvalidSerializedExpression,
            $"Unknown serialized expression node kind '{kind}'.",
            DiagnosticSeverity.Error,
            targetPath));
        return null;
    }

    private static ExpressionNode? ReadLiteralNode(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        if (!element.TryGetProperty("type", out var typeProp) || typeProp.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized literal expression is missing a required string 'type' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? typeStr = typeProp.GetString();
        if (string.IsNullOrWhiteSpace(typeStr) || AutomationTypeIdentifiers.IsClrAssemblyQualified(typeStr))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                $"Serialized literal expression has an invalid or forbidden CLR type identifier '{typeStr}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? normalizedType = AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier(typeStr);
        if (normalizedType is null)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                $"Serialized literal expression specifies unsupported literal type '{typeStr}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        bool hasValue = element.TryGetProperty("value", out var valueProp);
        if (!hasValue && normalizedType != AutomationTypeIdentifiers.Null)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                $"Serialized literal expression of type '{normalizedType}' is missing the required 'value' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        switch (normalizedType)
        {
            case AutomationTypeIdentifiers.Null:
                if (hasValue && valueProp.ValueKind != JsonValueKind.Null)
                {
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidSerializedExpression,
                        "Serialized 'null' literal expression must have a null 'value'.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    return null;
                }
                return LiteralExpression.Null();

            case AutomationTypeIdentifiers.String:
                if (valueProp.ValueKind != JsonValueKind.String)
                {
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidSerializedExpression,
                        $"Serialized 'string' literal expression requires a string value, but found '{valueProp.ValueKind}'.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    return null;
                }
                return LiteralExpression.String(valueProp.GetString()!);

            case AutomationTypeIdentifiers.Integer:
                if (valueProp.ValueKind != JsonValueKind.Number || !valueProp.TryGetInt32(out int intVal))
                {
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidSerializedExpression,
                        "Serialized 'int' literal expression requires a valid 32-bit integer value.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    return null;
                }
                return LiteralExpression.Int(intVal);

            case AutomationTypeIdentifiers.Long:
                if (valueProp.ValueKind != JsonValueKind.Number || !valueProp.TryGetInt64(out long longVal))
                {
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidSerializedExpression,
                        "Serialized 'long' literal expression requires a valid 64-bit integer value.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    return null;
                }
                return LiteralExpression.Long(longVal);

            case AutomationTypeIdentifiers.Double:
                if (valueProp.ValueKind != JsonValueKind.Number ||
                    !valueProp.TryGetDouble(out double dblVal) ||
                    double.IsNaN(dblVal) ||
                    double.IsInfinity(dblVal))
                {
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidSerializedExpression,
                        "Serialized 'double' literal expression requires a finite floating-point number value.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    return null;
                }
                return LiteralExpression.Double(dblVal);

            case AutomationTypeIdentifiers.Boolean:
                if (valueProp.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidSerializedExpression,
                        $"Serialized 'bool' literal expression requires a boolean value, but found '{valueProp.ValueKind}'.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    return null;
                }
                return LiteralExpression.Bool(valueProp.GetBoolean());

            default:
                diagnostics.Add(new PackageDiagnostic(
                    ExpressionDiagnosticCodes.InvalidSerializedExpression,
                    $"Type '{normalizedType}' is not supported as a literal expression.",
                    DiagnosticSeverity.Error,
                    targetPath));
                return null;
        }
    }

    private static ExpressionNode? ReadVariableNode(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        if ((!element.TryGetProperty("variableName", out var nameProp) &&
             !element.TryGetProperty("name", out nameProp)) ||
            nameProp.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized variable expression is missing a required string 'variableName' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? varName = nameProp.GetString();
        if (!ExpressionLexer.IsValidIdentifier(varName) || AutomationTypeIdentifiers.IsClrAssemblyQualified(varName))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                $"Serialized variable reference has an invalid variable identifier '{varName}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        return new VariableReferenceExpression(varName!);
    }

    private static ExpressionNode? ReadNodeOutputNode(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        if (!element.TryGetProperty("nodeId", out var nodeProp) || nodeProp.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized nodeOutput expression is missing a required string 'nodeId' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if ((!element.TryGetProperty("outputName", out var outProp) &&
             !element.TryGetProperty("output", out outProp)) ||
            outProp.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized nodeOutput expression is missing a required string 'outputName' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? nodeId = nodeProp.GetString();
        string? outputName = outProp.GetString();

        if (!ExpressionLexer.IsValidIdentifier(nodeId) || AutomationTypeIdentifiers.IsClrAssemblyQualified(nodeId))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                $"Serialized nodeOutput expression has an invalid nodeId '{nodeId}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if (!ExpressionLexer.IsValidIdentifier(outputName) || AutomationTypeIdentifiers.IsClrAssemblyQualified(outputName))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                $"Serialized nodeOutput expression has an invalid outputName '{outputName}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        return new NodeOutputReferenceExpression(nodeId!, outputName!);
    }

    private static ExpressionNode? ReadPropertyAccessNode(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath,
        int depth)
    {
        if (!element.TryGetProperty("target", out var targetProp))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized propertyAccess expression is missing a required 'target' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if ((!element.TryGetProperty("propertyName", out var propNameElem) &&
             !element.TryGetProperty("property", out propNameElem)) ||
            propNameElem.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized propertyAccess expression is missing a required string 'propertyName' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? propertyName = propNameElem.GetString();
        if (!ExpressionLexer.IsValidIdentifier(propertyName) || AutomationTypeIdentifiers.IsClrAssemblyQualified(propertyName))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                $"Serialized propertyAccess expression has an invalid propertyName '{propertyName}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        var target = ReadExpressionElement(targetProp, diagnostics, targetPath, depth + 1);
        if (target is null)
            return null;

        return new PropertyAccessExpression(target, propertyName!);
    }

    private static ExpressionNode? ReadUnaryNode(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath,
        int depth)
    {
        if (!element.TryGetProperty("operator", out var opProp) || opProp.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized unary expression is missing a required string 'operator' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? opStr = opProp.GetString();
        if (!ExpressionOperators.TryParseUnaryOperator(opStr, out var unaryOp))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.UnknownExpressionOperator,
                $"Serialized unary expression contains unknown unary operator '{opStr}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if (!element.TryGetProperty("operand", out var operandProp))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized unary expression is missing a required 'operand' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        var operand = ReadExpressionElement(operandProp, diagnostics, targetPath, depth + 1);
        if (operand is null)
            return null;

        return new UnaryExpression(unaryOp, operand);
    }

    private static ExpressionNode? ReadBinaryNode(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath,
        int depth)
    {
        if (!element.TryGetProperty("operator", out var opProp) || opProp.ValueKind != JsonValueKind.String)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized binary expression is missing a required string 'operator' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        string? opStr = opProp.GetString();
        if (!ExpressionOperators.TryParseBinaryOperator(opStr, out var binaryOp))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.UnknownExpressionOperator,
                $"Serialized binary expression contains unknown binary operator '{opStr}'.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if (!element.TryGetProperty("left", out var leftProp))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized binary expression is missing a required 'left' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        if (!element.TryGetProperty("right", out var rightProp))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized binary expression is missing a required 'right' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        var left = ReadExpressionElement(leftProp, diagnostics, targetPath, depth + 1);
        var right = ReadExpressionElement(rightProp, diagnostics, targetPath, depth + 1);
        if (left is null || right is null)
            return null;

        return new BinaryExpression(binaryOp, left, right);
    }

    private static ExpressionNode? ReadGroupNode(
        JsonElement element,
        List<PackageDiagnostic> diagnostics,
        string? targetPath,
        int depth)
    {
        if (!element.TryGetProperty("expression", out var innerProp) &&
            !element.TryGetProperty("inner", out innerProp))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidSerializedExpression,
                "Serialized group expression is missing a required 'expression' property.",
                DiagnosticSeverity.Error,
                targetPath));
            return null;
        }

        var inner = ReadExpressionElement(innerProp, diagnostics, targetPath, depth + 1);
        if (inner is null)
            return null;

        return new GroupExpression(inner);
    }

    private static void WriteLiteralJsonValue(Utf8JsonWriter writer, string propertyName, LiteralExpression literal)
    {
        writer.WritePropertyName(propertyName);
        if (literal.Value is null || literal.LiteralType.Kind == AutomationTypeKind.Null)
        {
            writer.WriteNullValue();
            return;
        }

        switch (literal.Value)
        {
            case string s:
                writer.WriteStringValue(s);
                break;
            case int i:
                writer.WriteNumberValue(i);
                break;
            case long l:
                writer.WriteNumberValue(l);
                break;
            case double d:
                writer.WriteNumberValue(d);
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            default:
                writer.WriteStringValue(Convert.ToString(literal.Value, CultureInfo.InvariantCulture));
                break;
        }
    }

    private static void FormatNode(ExpressionNode node, StringBuilder sb)
    {
        switch (node)
        {
            case LiteralExpression literal:
                FormatLiteral(literal, sb);
                break;

            case VariableReferenceExpression variableRef:
                sb.Append(variableRef.VariableName);
                break;

            case NodeOutputReferenceExpression nodeOutRef:
                sb.Append("node.");
                sb.Append(nodeOutRef.NodeId);
                sb.Append('.');
                sb.Append(nodeOutRef.OutputName);
                break;

            case PropertyAccessExpression propAccess:
                if (propAccess.Target is BinaryExpression or UnaryExpression)
                {
                    sb.Append('(');
                    FormatNode(propAccess.Target, sb);
                    sb.Append(')');
                }
                else
                {
                    FormatNode(propAccess.Target, sb);
                }
                sb.Append('.');
                sb.Append(propAccess.PropertyName);
                break;

            case UnaryExpression unary:
                sb.Append(unary.Operator.ToSymbol());
                if (unary.Operand is BinaryExpression ||
                    (unary.Operand is UnaryExpression innerUnary &&
                     ((unary.Operator == ExpressionUnaryOperator.Negate && innerUnary.Operator == ExpressionUnaryOperator.Negate) ||
                      (unary.Operator == ExpressionUnaryOperator.Plus && innerUnary.Operator == ExpressionUnaryOperator.Plus))))
                {
                    sb.Append(' ');
                }
                FormatNode(unary.Operand, sb);
                break;

            case BinaryExpression binary:
                FormatBinaryOperand(binary.Left, binary.Operator, isRightOperand: false, sb);
                sb.Append(' ');
                sb.Append(binary.Operator.ToSymbol());
                sb.Append(' ');
                FormatBinaryOperand(binary.Right, binary.Operator, isRightOperand: true, sb);
                break;

            case GroupExpression group:
                sb.Append('(');
                FormatNode(group.InnerExpression, sb);
                sb.Append(')');
                break;
        }
    }

    private static void FormatBinaryOperand(
        ExpressionNode child,
        ExpressionBinaryOperator parentOp,
        bool isRightOperand,
        StringBuilder sb)
    {
        if (child is BinaryExpression childBin)
        {
            int parentPrec = parentOp.GetPrecedence();
            int childPrec = childBin.Operator.GetPrecedence();
            bool needsParens = childPrec < parentPrec || (isRightOperand && childPrec == parentPrec);
            if (needsParens)
            {
                sb.Append('(');
                FormatNode(child, sb);
                sb.Append(')');
                return;
            }
        }

        FormatNode(child, sb);
    }

    private static void FormatLiteral(LiteralExpression literal, StringBuilder sb)
    {
        if (literal.Value is null || literal.LiteralType.Kind == AutomationTypeKind.Null)
        {
            sb.Append("null");
            return;
        }

        switch (literal.Value)
        {
            case string s:
                sb.Append('"');
                foreach (char c in s)
                {
                    switch (c)
                    {
                        case '"':
                            sb.Append("\\\"");
                            break;
                        case '\\':
                            sb.Append("\\\\");
                            break;
                        case '\n':
                            sb.Append("\\n");
                            break;
                        case '\r':
                            sb.Append("\\r");
                            break;
                        case '\t':
                            sb.Append("\\t");
                            break;
                        case '\0':
                            sb.Append("\\0");
                            break;
                        default:
                            sb.Append(c);
                            break;
                    }
                }
                sb.Append('"');
                break;

            case int i:
                sb.Append(i.ToString(CultureInfo.InvariantCulture));
                break;

            case long l:
                sb.Append(l.ToString(CultureInfo.InvariantCulture));
                sb.Append('L');
                break;

            case double d:
                string formatted = d.ToString("R", CultureInfo.InvariantCulture);
                if (!formatted.Contains('.') && !formatted.Contains('E') && !formatted.Contains('e'))
                {
                    formatted += ".0";
                }
                sb.Append(formatted);
                break;

            case bool b:
                sb.Append(b ? "true" : "false");
                break;

            default:
                sb.Append(Convert.ToString(literal.Value, CultureInfo.InvariantCulture));
                break;
        }
    }
}
