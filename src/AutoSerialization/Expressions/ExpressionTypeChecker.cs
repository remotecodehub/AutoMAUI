using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Static semantic and type checker for AutoMAUI expressions (Issue #11).
/// Integrates directly with the Issue #10 Type System (<see cref="AutomationTypeDescriptor"/>,
/// <see cref="AutomationTypeRegistry"/>, <see cref="AutomationTypeCompatibility"/>) without
/// loading assemblies, executing plugins, or evaluating runtime values.
/// </summary>
public static class ExpressionTypeChecker
{
    /// <summary>
    /// Parses and type-checks the given expression string using the specified <see cref="ExpressionValidationOptions"/>.
    /// </summary>
    public static ExpressionTypeCheckResult Validate(
        string? expressionText,
        ExpressionValidationOptions? options = null)
    {
        options ??= ExpressionValidationOptions.Default;
        var parseResult = ExpressionParser.Parse(expressionText, options.TargetPath);
        if (!parseResult.IsValid || parseResult.Expression is null)
        {
            return new ExpressionTypeCheckResult(
                null,
                null,
                new Dictionary<ExpressionNode, AutomationTypeDescriptor>(),
                parseResult.Diagnostics);
        }

        return Validate(parseResult.Expression, options);
    }

    /// <summary>
    /// Type-checks a parsed <see cref="ExpressionNode"/> AST using the specified <see cref="ExpressionValidationOptions"/>.
    /// </summary>
    public static ExpressionTypeCheckResult Validate(
        ExpressionNode expression,
        ExpressionValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(expression);
        options ??= ExpressionValidationOptions.Default;

        var diagnostics = new List<PackageDiagnostic>();
        var nodeTypes = new Dictionary<ExpressionNode, AutomationTypeDescriptor>(ReferenceEqualityComparer.Instance);
        var context = new TypeCheckContext(options, diagnostics, nodeTypes);

        var rootType = context.InferType(expression, isPropertyAccessTarget: false);

        if (diagnostics.Count == 0 && rootType.Kind == AutomationTypeKind.Void)
        {
            context.AddError(
                ExpressionDiagnosticCodes.InvalidSemanticExpression,
                "Expression cannot evaluate to type 'void'.");
            rootType = AutomationTypeDescriptor.Unknown("void");
        }

        if (diagnostics.Count == 0 &&
            options.ExpectedResultType is not null &&
            rootType.Kind != AutomationTypeKind.Unknown)
        {
            context.ValidateExpectedType(rootType, options.ExpectedResultType);
        }

        return new ExpressionTypeCheckResult(
            expression,
            rootType,
            nodeTypes,
            diagnostics);
    }

    private sealed class TypeCheckContext
    {
        private readonly ExpressionValidationOptions _options;
        private readonly List<PackageDiagnostic> _diagnostics;
        private readonly Dictionary<ExpressionNode, AutomationTypeDescriptor> _nodeTypes;
        private readonly Dictionary<string, AutomationGraphNode> _graphNodeMap;
        private readonly Dictionary<string, AutomationTypeDescriptor> _graphVariableTypes;
        private readonly bool _requireDeclaredVariables;
        private readonly bool _requireKnownNodes;

        public TypeCheckContext(
            ExpressionValidationOptions options,
            List<PackageDiagnostic> diagnostics,
            Dictionary<ExpressionNode, AutomationTypeDescriptor> nodeTypes)
        {
            _options = options;
            _diagnostics = diagnostics;
            _nodeTypes = nodeTypes;

            _graphNodeMap = new Dictionary<string, AutomationGraphNode>(StringComparer.Ordinal);
            _graphVariableTypes = new Dictionary<string, AutomationTypeDescriptor>(StringComparer.Ordinal);

            if (options.GraphDocument?.Nodes is not null)
            {
                foreach (var node in options.GraphDocument.Nodes)
                {
                    if (node is null || string.IsNullOrWhiteSpace(node.Id))
                        continue;

                    _graphNodeMap.TryAdd(node.Id, node);

                    if ((string.Equals(node.Kind, GraphNodeKinds.VariableRead, StringComparison.Ordinal) ||
                         string.Equals(node.Kind, GraphNodeKinds.VariableWrite, StringComparison.Ordinal)) &&
                        node.Variable is not null &&
                        !string.IsNullOrWhiteSpace(node.Variable.VariableName))
                    {
                        var varType = ResolveGraphVariableNodeType(node);
                        if (varType is not null)
                        {
                            _graphVariableTypes.TryAdd(node.Variable.VariableName, varType);
                        }
                    }
                }
            }

            _requireDeclaredVariables = options.RequireDeclaredVariables ?? (options.TypeRegistry is not null);
            _requireKnownNodes = options.RequireKnownNodes ?? (options.GraphDocument is not null || options.TypeRegistry is not null);
        }

        public void AddError(string code, string message)
        {
            _diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Error, _options.TargetPath));
        }

        public AutomationTypeDescriptor InferType(ExpressionNode node, bool isPropertyAccessTarget)
        {
            var type = node switch
            {
                LiteralExpression literal => InferLiteralType(literal),
                VariableReferenceExpression varRef => InferVariableType(varRef, isPropertyAccessTarget),
                NodeOutputReferenceExpression nodeOutRef => InferNodeOutputType(nodeOutRef),
                PropertyAccessExpression propAccess => InferPropertyAccessType(propAccess),
                UnaryExpression unary => InferUnaryType(unary),
                BinaryExpression binary => InferBinaryType(binary),
                GroupExpression group => InferType(group.InnerExpression, isPropertyAccessTarget),
                _ => AutomationTypeDescriptor.Unknown("unsupported")
            };

            _nodeTypes[node] = type;
            return type;
        }

        public void ValidateExpectedType(AutomationTypeDescriptor actualType, AutomationTypeDescriptor expectedType)
        {
            // When no TypeRegistry is supplied and an expression resolves to untyped 'object'
            // (for example a symbolic variable or untyped property in a structural graph test),
            // allow assignment unless the expected type is void.
            if (_options.TypeRegistry is null &&
                actualType.Kind == AutomationTypeKind.Primitive &&
                actualType.TypeId == AutomationTypeIdentifiers.Object &&
                !actualType.IsNullable)
            {
                return;
            }

            var compatibility = AutomationTypeCompatibility.Evaluate(actualType, expectedType);

            if (compatibility.IsAssignable)
                return;

            // Check if the only incompatibility is nullability (e.g. bool? assigned to bool)
            if (actualType.IsNullable && !expectedType.IsNullable)
            {
                var nonNullActual = actualType.WithNullability(false);
                if (AutomationTypeCompatibility.IsAssignable(nonNullActual, expectedType))
                {
                    if (!_options.AllowNullableOperands)
                    {
                        AddError(
                            ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                            $"Expression of nullable type '{actualType}' cannot be used where non-nullable '{expectedType}' is required.");
                    }
                    return;
                }
            }

            if (actualType.Kind == AutomationTypeKind.Null && !expectedType.IsNullable)
            {
                if (!_options.AllowNullableOperands)
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                        $"Literal 'null' cannot be used where non-nullable type '{expectedType}' is required.");
                }
                return;
            }

            AddError(
                ExpressionDiagnosticCodes.UnsupportedExpressionConversion,
                $"Expression evaluates to type '{actualType}', which cannot be implicitly converted to required type '{expectedType}'.");
        }

        private AutomationTypeDescriptor InferLiteralType(LiteralExpression literal)
        {
            var type = literal.LiteralType;
            if (type is null || string.IsNullOrWhiteSpace(type.TypeId) || AutomationTypeIdentifiers.IsClrAssemblyQualified(type.TypeId))
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                    $"Literal expression has an invalid or forbidden type descriptor '{type?.TypeId}'.");
                return AutomationTypeDescriptor.Unknown("invalid-literal");
            }

            if (type.Kind == AutomationTypeKind.Null)
            {
                if (literal.Value is not null)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                        "Null literal expression must have a null value.");
                    return AutomationTypeDescriptor.Unknown("null");
                }
                return AutomationTypeDescriptor.Null;
            }

            if (type.Kind == AutomationTypeKind.Void || type.Kind == AutomationTypeKind.Unknown)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                    $"Literal expression cannot have type '{type.TypeId}'.");
                return AutomationTypeDescriptor.Unknown(type.TypeId);
            }

            return type;
        }

        private AutomationTypeDescriptor InferVariableType(
            VariableReferenceExpression varRef,
            bool isPropertyAccessTarget)
        {
            string varName = varRef.VariableName;
            if (!ExpressionLexer.IsValidIdentifier(varName) || AutomationTypeIdentifiers.IsClrAssemblyQualified(varName))
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Variable reference '{varName}' is not a valid automation variable identifier.");
                return AutomationTypeDescriptor.Unknown(varName);
            }

            if (TryLookupDeclaredVariable(varName, out var declaredType))
            {
                if (declaredType.Kind == AutomationTypeKind.Void)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidSemanticExpression,
                        $"Variable '{varName}' has invalid type 'void'.");
                    return AutomationTypeDescriptor.Unknown(varName);
                }

                return declaredType;
            }

            // If this identifier matches a graph node ID and is NOT being accessed via .output,
            // referencing a node directly without an output port is invalid.
            if (!isPropertyAccessTarget && _graphNodeMap.ContainsKey(varName))
            {
                AddError(
                    ExpressionDiagnosticCodes.UnknownOutputReference,
                    $"Graph node '{varName}' cannot be referenced directly as a value without specifying an output port (e.g., 'node.{varName}.output').");
                return AutomationTypeDescriptor.Unknown(varName);
            }

            if (_requireDeclaredVariables)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnknownVariableReference,
                    $"Variable '{varName}' is not declared in the current expression validation context.");
                return AutomationTypeDescriptor.Unknown(varName);
            }

            return AutomationTypeDescriptor.Object;
        }

        private AutomationTypeDescriptor InferNodeOutputType(NodeOutputReferenceExpression nodeOutRef)
        {
            string nodeId = nodeOutRef.NodeId;
            string outputName = nodeOutRef.OutputName;

            if (!ExpressionLexer.IsValidIdentifier(nodeId) || AutomationTypeIdentifiers.IsClrAssemblyQualified(nodeId))
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Node reference '{nodeId}' is not a valid node identifier.");
                return AutomationTypeDescriptor.Unknown(nodeId);
            }

            if (!ExpressionLexer.IsValidIdentifier(outputName) || AutomationTypeIdentifiers.IsClrAssemblyQualified(outputName))
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Output reference '{outputName}' on node '{nodeId}' is not a valid output identifier.");
                return AutomationTypeDescriptor.Unknown(outputName);
            }

            return ResolveNodeOutput(nodeId, outputName);
        }

        private AutomationTypeDescriptor InferPropertyAccessType(PropertyAccessExpression propAccess)
        {
            string propName = propAccess.PropertyName;
            if (!ExpressionLexer.IsValidIdentifier(propName) || AutomationTypeIdentifiers.IsClrAssemblyQualified(propName))
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Property name '{propName}' is not a valid property identifier.");
                return AutomationTypeDescriptor.Unknown(propName);
            }

            // Support shorthand "<nodeId>.<outputName>" when <nodeId> is a known graph node and not a declared variable
            if (propAccess.Target is VariableReferenceExpression rootIdent &&
                !TryLookupDeclaredVariable(rootIdent.VariableName, out _) &&
                (_graphNodeMap.ContainsKey(rootIdent.VariableName) ||
                 (_options.TypeRegistry is not null && _options.TypeRegistry.HasNodeOutputs(rootIdent.VariableName))))
            {
                var nodeOutType = ResolveNodeOutput(rootIdent.VariableName, propName);
                _nodeTypes[rootIdent] = nodeOutType;
                return nodeOutType;
            }

            var targetType = InferType(propAccess.Target, isPropertyAccessTarget: true);
            if (targetType.Kind == AutomationTypeKind.Unknown)
            {
                return targetType;
            }

            if (targetType.IsNullable && !_options.AllowNullableOperands)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                    $"Cannot access property '{propName}' on nullable target of type '{targetType}'.");
                return AutomationTypeDescriptor.Unknown(propName);
            }

            if (targetType.Kind == AutomationTypeKind.Primitive &&
                targetType.TypeId == AutomationTypeIdentifiers.Object)
            {
                if (_options.TypeRegistry is null)
                {
                    return AutomationTypeDescriptor.Object;
                }

                AddError(
                    ExpressionDiagnosticCodes.InvalidPropertyAccessTarget,
                    $"Cannot access property '{propName}' on untyped 'object'. Use a structured type descriptor.");
                return AutomationTypeDescriptor.Unknown(propName);
            }

            if (targetType.Kind != AutomationTypeKind.Structured)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidPropertyAccessTarget,
                    $"Cannot access property '{propName}' on non-structured type '{targetType}'.");
                return AutomationTypeDescriptor.Unknown(propName);
            }

            if (_options.TypeRegistry is null ||
                !_options.TypeRegistry.TryGetStructuredType(targetType.TypeId, out var structuredType) ||
                structuredType is null)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnresolvedExpressionReference,
                    $"Cannot resolve property '{propName}' because structured type '{targetType.TypeId}' is not registered in the type registry.");
                return AutomationTypeDescriptor.Unknown(propName);
            }

            var propDescriptor = structuredType.Properties?.FirstOrDefault(p =>
                p is not null && string.Equals(p.Name, propName, StringComparison.Ordinal));
            if (propDescriptor is null)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnknownPropertyReference,
                    $"Property '{propName}' is not declared on structured type '{targetType.TypeId}'.");
                return AutomationTypeDescriptor.Unknown(propName);
            }

            if (propDescriptor.Type.Kind == AutomationTypeKind.Void)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidSemanticExpression,
                    $"Property '{propName}' on structured type '{targetType.TypeId}' has invalid type 'void'.");
                return AutomationTypeDescriptor.Unknown(propName);
            }

            return propDescriptor.Type;
        }

        private AutomationTypeDescriptor InferUnaryType(UnaryExpression unary)
        {
            var operandType = InferType(unary.Operand, isPropertyAccessTarget: false);
            if (operandType.Kind == AutomationTypeKind.Unknown)
            {
                return operandType;
            }

            if (operandType.Kind == AutomationTypeKind.Void)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidSemanticExpression,
                    $"Unary operator '{unary.Operator.ToSymbol()}' cannot be applied to an operand of type 'void'.");
                return AutomationTypeDescriptor.Unknown("void");
            }

            if (operandType.IsNullable && !_options.AllowNullableOperands)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                    $"Unary operator '{unary.Operator.ToSymbol()}' cannot be applied to nullable operand of type '{operandType}'.");
                return unary.Operator == ExpressionUnaryOperator.Not
                    ? AutomationTypeDescriptor.Boolean
                    : AutomationTypeDescriptor.Unknown(operandType.TypeId);
            }

            if (_options.TypeRegistry is null &&
                operandType.Kind == AutomationTypeKind.Primitive &&
                operandType.TypeId == AutomationTypeIdentifiers.Object)
            {
                return unary.Operator == ExpressionUnaryOperator.Not
                    ? AutomationTypeDescriptor.Boolean
                    : AutomationTypeDescriptor.Double;
            }

            switch (unary.Operator)
            {
                case ExpressionUnaryOperator.Not:
                    if (operandType.Kind != AutomationTypeKind.Primitive ||
                        operandType.TypeId != AutomationTypeIdentifiers.Boolean)
                    {
                        AddError(
                            ExpressionDiagnosticCodes.IncompatibleExpressionOperator,
                            $"Logical negation operator '!' requires a 'bool' operand, but found '{operandType}'.");
                        return AutomationTypeDescriptor.Unknown("bool");
                    }
                    return AutomationTypeDescriptor.Boolean;

                case ExpressionUnaryOperator.Negate:
                case ExpressionUnaryOperator.Plus:
                    if (!IsNumericPrimitive(operandType))
                    {
                        AddError(
                            ExpressionDiagnosticCodes.IncompatibleExpressionOperator,
                            $"Unary operator '{unary.Operator.ToSymbol()}' requires a numeric operand ('int', 'long', or 'double'), but found '{operandType}'.");
                        return AutomationTypeDescriptor.Unknown(operandType.TypeId);
                    }
                    return operandType;

                default:
                    AddError(
                        ExpressionDiagnosticCodes.UnknownExpressionOperator,
                        $"Unsupported unary operator '{unary.Operator}'.");
                    return AutomationTypeDescriptor.Unknown("unary");
            }
        }

        private AutomationTypeDescriptor InferBinaryType(BinaryExpression binary)
        {
            var leftType = InferType(binary.Left, isPropertyAccessTarget: false);
            var rightType = InferType(binary.Right, isPropertyAccessTarget: false);

            if (leftType.Kind == AutomationTypeKind.Unknown || rightType.Kind == AutomationTypeKind.Unknown)
            {
                return AutomationTypeDescriptor.Unknown("unknown");
            }

            if (leftType.Kind == AutomationTypeKind.Void || rightType.Kind == AutomationTypeKind.Void)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidSemanticExpression,
                    $"Binary operator '{binary.Operator.ToSymbol()}' cannot be applied to 'void' operand(s).");
                return AutomationTypeDescriptor.Unknown("void");
            }

            if (binary.Operator.IsLogical())
            {
                return InferLogicalBinaryType(binary.Operator, leftType, rightType);
            }

            if (binary.Operator.IsArithmetic())
            {
                return InferArithmeticBinaryType(binary, leftType, rightType);
            }

            if (binary.Operator.IsComparison())
            {
                return InferComparisonBinaryType(binary.Operator, leftType, rightType);
            }

            if (binary.Operator.IsEquality())
            {
                return InferEqualityBinaryType(binary.Operator, leftType, rightType);
            }

            AddError(
                ExpressionDiagnosticCodes.UnknownExpressionOperator,
                $"Unsupported binary operator '{binary.Operator}'.");
            return AutomationTypeDescriptor.Unknown("binary");
        }

        private AutomationTypeDescriptor InferLogicalBinaryType(
            ExpressionBinaryOperator op,
            AutomationTypeDescriptor leftType,
            AutomationTypeDescriptor rightType)
        {
            if ((leftType.IsNullable || rightType.IsNullable) && !_options.AllowNullableOperands)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                    $"Logical operator '{op.ToSymbol()}' cannot be applied to nullable operand(s) '{leftType}' and '{rightType}'.");
                return AutomationTypeDescriptor.Unknown("bool");
            }

            bool leftOk = IsBooleanOrUntyped(leftType);
            bool rightOk = IsBooleanOrUntyped(rightType);

            if (!leftOk || !rightOk)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Logical operator '{op.ToSymbol()}' requires 'bool' operands, but found '{leftType}' and '{rightType}'.");
                return AutomationTypeDescriptor.Unknown("bool");
            }

            return AutomationTypeDescriptor.Boolean;
        }

        private AutomationTypeDescriptor InferArithmeticBinaryType(
            BinaryExpression binary,
            AutomationTypeDescriptor leftType,
            AutomationTypeDescriptor rightType)
        {
            var op = binary.Operator;

            if ((leftType.IsNullable || rightType.IsNullable) && !_options.AllowNullableOperands)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                    $"Arithmetic operator '{op.ToSymbol()}' cannot be applied to nullable operand(s) '{leftType}' and '{rightType}'.");
                return AutomationTypeDescriptor.Unknown("arithmetic");
            }

            if (op is ExpressionBinaryOperator.Divide or ExpressionBinaryOperator.Modulo &&
                IsConstantZero(binary.Right))
            {
                AddError(
                    ExpressionDiagnosticCodes.ExpressionDivisionByZero,
                    $"Arithmetic operator '{op.ToSymbol()}' has a constant zero divisor.");
                return AutomationTypeDescriptor.Unknown("div0");
            }

            // Explicit string + string concatenation (both must be string; no implicit int/bool to string coercion)
            if (op == ExpressionBinaryOperator.Add &&
                leftType.Kind == AutomationTypeKind.Primitive &&
                rightType.Kind == AutomationTypeKind.Primitive &&
                leftType.TypeId == AutomationTypeIdentifiers.String &&
                rightType.TypeId == AutomationTypeIdentifiers.String)
            {
                return AutomationTypeDescriptor.String;
            }

            bool leftUntyped = IsUntypedObject(leftType);
            bool rightUntyped = IsUntypedObject(rightType);

            if (leftUntyped && rightUntyped)
            {
                return AutomationTypeDescriptor.Double;
            }

            if (leftUntyped && IsNumericPrimitive(rightType))
            {
                return rightType.WithNullability(false);
            }

            if (rightUntyped && IsNumericPrimitive(leftType))
            {
                return leftType.WithNullability(false);
            }

            if (!IsNumericPrimitive(leftType) || !IsNumericPrimitive(rightType))
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Arithmetic operator '{op.ToSymbol()}' cannot be applied to operands of type '{leftType}' and '{rightType}'.");
                return AutomationTypeDescriptor.Unknown("arithmetic");
            }

            // Numeric promotion: int -> long -> double
            if (leftType.TypeId == AutomationTypeIdentifiers.Double || rightType.TypeId == AutomationTypeIdentifiers.Double)
                return AutomationTypeDescriptor.Double;

            if (leftType.TypeId == AutomationTypeIdentifiers.Long || rightType.TypeId == AutomationTypeIdentifiers.Long)
                return AutomationTypeDescriptor.Long;

            return AutomationTypeDescriptor.Integer;
        }

        private AutomationTypeDescriptor InferComparisonBinaryType(
            ExpressionBinaryOperator op,
            AutomationTypeDescriptor leftType,
            AutomationTypeDescriptor rightType)
        {
            if ((leftType.IsNullable || rightType.IsNullable) && !_options.AllowNullableOperands)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                    $"Comparison operator '{op.ToSymbol()}' cannot be applied to nullable operand(s) '{leftType}' and '{rightType}'.");
                return AutomationTypeDescriptor.Unknown("bool");
            }

            bool leftUntyped = IsUntypedObject(leftType);
            bool rightUntyped = IsUntypedObject(rightType);

            if ((leftUntyped && (rightUntyped || IsNumericPrimitive(rightType) || rightType.TypeId == AutomationTypeIdentifiers.DateTime)) ||
                (rightUntyped && (IsNumericPrimitive(leftType) || leftType.TypeId == AutomationTypeIdentifiers.DateTime)))
            {
                return AutomationTypeDescriptor.Boolean;
            }

            if (IsNumericPrimitive(leftType) && IsNumericPrimitive(rightType))
            {
                return AutomationTypeDescriptor.Boolean;
            }

            if (leftType.Kind == AutomationTypeKind.Primitive &&
                rightType.Kind == AutomationTypeKind.Primitive &&
                leftType.TypeId == AutomationTypeIdentifiers.DateTime &&
                rightType.TypeId == AutomationTypeIdentifiers.DateTime)
            {
                return AutomationTypeDescriptor.Boolean;
            }

            AddError(
                ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                $"Comparison operator '{op.ToSymbol()}' cannot be applied to operands of type '{leftType}' and '{rightType}'.");
            return AutomationTypeDescriptor.Unknown("bool");
        }

        private AutomationTypeDescriptor InferEqualityBinaryType(
            ExpressionBinaryOperator op,
            AutomationTypeDescriptor leftType,
            AutomationTypeDescriptor rightType)
        {
            if (leftType.Kind == AutomationTypeKind.Null && rightType.Kind == AutomationTypeKind.Null)
            {
                return AutomationTypeDescriptor.Boolean;
            }

            if (leftType.Kind == AutomationTypeKind.Null || rightType.Kind == AutomationTypeKind.Null)
            {
                var otherType = leftType.Kind == AutomationTypeKind.Null ? rightType : leftType;
                if (!otherType.IsNullable &&
                    !IsUntypedObject(otherType) &&
                    !_options.AllowNullableOperands)
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                        $"Equality operator '{op.ToSymbol()}' cannot compare non-nullable type '{otherType}' with 'null'.");
                    return AutomationTypeDescriptor.Unknown("bool");
                }

                return AutomationTypeDescriptor.Boolean;
            }

            if (IsUntypedObject(leftType) || IsUntypedObject(rightType))
            {
                return AutomationTypeDescriptor.Boolean;
            }

            var leftNonNull = leftType.WithNullability(false);
            var rightNonNull = rightType.WithNullability(false);

            bool compatible =
                AutomationTypeCompatibility.IsAssignable(leftNonNull, rightNonNull) ||
                AutomationTypeCompatibility.IsAssignable(rightNonNull, leftNonNull);

            if (!compatible)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Equality operator '{op.ToSymbol()}' cannot be applied to incompatible types '{leftType}' and '{rightType}'.");
                return AutomationTypeDescriptor.Unknown("bool");
            }

            return AutomationTypeDescriptor.Boolean;
        }

        private AutomationTypeDescriptor ResolveNodeOutput(string nodeId, string outputName)
        {
            if (_options.TypeRegistry is not null &&
                _options.TypeRegistry.TryGetNodeOutputType(nodeId, outputName, out var registeredOutputType) &&
                registeredOutputType is not null)
            {
                if (registeredOutputType.Kind == AutomationTypeKind.Void)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidSemanticExpression,
                        $"Output '{outputName}' on node '{nodeId}' has type 'void' and cannot be referenced in an expression.");
                    return AutomationTypeDescriptor.Unknown(outputName);
                }
                return registeredOutputType;
            }

            if (_options.GraphDocument is null)
            {
                if (_options.TypeRegistry is not null && _options.TypeRegistry.HasNodeOutputs(nodeId))
                {
                    AddError(
                        ExpressionDiagnosticCodes.UnknownOutputReference,
                        $"Node '{nodeId}' does not declare an output port named '{outputName}'.");
                    return AutomationTypeDescriptor.Unknown(outputName);
                }

                if (_requireKnownNodes)
                {
                    AddError(
                        ExpressionDiagnosticCodes.UnknownNodeReference,
                        $"Cannot resolve node output reference '{nodeId}.{outputName}' because no graph document was provided.");
                    return AutomationTypeDescriptor.Unknown(nodeId);
                }

                return AutomationTypeDescriptor.Object;
            }

            if (!_graphNodeMap.TryGetValue(nodeId, out var node))
            {
                AddError(
                    ExpressionDiagnosticCodes.UnknownNodeReference,
                    $"Referenced graph node '{nodeId}' was not found in graph '{_options.GraphDocument.Id}'.");
                return AutomationTypeDescriptor.Unknown(nodeId);
            }

            // 1. Check explicit node Outputs dictionary first
            if (node.Outputs is not null && node.Outputs.Count > 0)
            {
                foreach (var kvp in node.Outputs)
                {
                    if (string.Equals(kvp.Key, outputName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (kvp.Value.Kind == AutomationTypeKind.Void)
                        {
                            AddError(
                                ExpressionDiagnosticCodes.InvalidSemanticExpression,
                                $"Output '{outputName}' on node '{nodeId}' has type 'void' and cannot be referenced in an expression.");
                            return AutomationTypeDescriptor.Unknown(outputName);
                        }
                        return kvp.Value;
                    }
                }

                // If the node has a single primary output and the user accessed a property on that structured output
                // via shorthand <nodeId>.<propertyName>, check if the single output is a structured type with that property!
                if (node.Outputs.Count == 1 && _options.TypeRegistry is not null)
                {
                    var singleOutput = node.Outputs.Values.First();
                    if (singleOutput.Kind == AutomationTypeKind.Structured &&
                        !singleOutput.IsNullable &&
                        _options.TypeRegistry.TryGetStructuredType(singleOutput.TypeId, out var singleStruct) &&
                        singleStruct is not null)
                    {
                        var structProp = singleStruct.Properties?.FirstOrDefault(p =>
                            p is not null && string.Equals(p.Name, outputName, StringComparison.Ordinal));
                        if (structProp is not null)
                        {
                            return structProp.Type;
                        }
                    }
                }

                AddError(
                    ExpressionDiagnosticCodes.UnknownOutputReference,
                    $"Node '{nodeId}' does not declare an output port named '{outputName}'.");
                return AutomationTypeDescriptor.Unknown(outputName);
            }

            // 2. Check Action node via TypeRegistry service metadata
            if (string.Equals(node.Kind, GraphNodeKinds.Action, StringComparison.Ordinal) &&
                node.Service is not null &&
                _options.TypeRegistry is not null &&
                _options.TypeRegistry.TryGetService(node.Service.ServiceId, out var serviceDesc) &&
                serviceDesc is not null)
            {
                var action = serviceDesc.Actions?.FirstOrDefault(a =>
                    string.Equals(a.Id, node.Service.ActionId, StringComparison.OrdinalIgnoreCase));
                if (action is not null)
                {
                    if (action.Output is null)
                    {
                        AddError(
                            ExpressionDiagnosticCodes.UnknownOutputReference,
                            $"Action '{node.Service.ServiceId}.{node.Service.ActionId}' on node '{nodeId}' has no output port '{outputName}'.");
                        return AutomationTypeDescriptor.Unknown(outputName);
                    }

                    bool matchesPort =
                        string.Equals(action.Output.Id, outputName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(outputName, GraphPortNames.Output, StringComparison.OrdinalIgnoreCase);

                    var actionOutType = AutomationTypeDescriptor.FromPublicTypeDescriptor(action.Output.Type);
                    if (matchesPort)
                    {
                        if (actionOutType.Kind == AutomationTypeKind.Void)
                        {
                            AddError(
                                ExpressionDiagnosticCodes.InvalidSemanticExpression,
                                $"Output '{outputName}' on node '{nodeId}' has type 'void'.");
                            return AutomationTypeDescriptor.Unknown(outputName);
                        }
                        return actionOutType;
                    }

                    // Support shorthand <nodeId>.<structuredProperty> when the action's single output is a structured type
                    if (actionOutType.Kind == AutomationTypeKind.Structured &&
                        !actionOutType.IsNullable &&
                        _options.TypeRegistry.TryGetStructuredType(actionOutType.TypeId, out var outStruct) &&
                        outStruct is not null)
                    {
                        var structProp = outStruct.Properties?.FirstOrDefault(p =>
                            p is not null && string.Equals(p.Name, outputName, StringComparison.Ordinal));
                        if (structProp is not null)
                        {
                            return structProp.Type;
                        }
                    }

                    AddError(
                        ExpressionDiagnosticCodes.UnknownOutputReference,
                        $"Node '{nodeId}' action '{node.Service.ActionId}' does not expose an output named '{outputName}'.");
                    return AutomationTypeDescriptor.Unknown(outputName);
                }
            }

            // 3. Check Property node
            if (string.Equals(node.Kind, GraphNodeKinds.Property, StringComparison.Ordinal) &&
                node.Property is not null)
            {
                bool matchesPropNode =
                    string.Equals(outputName, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(outputName, GraphPortNames.Output, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(outputName, node.Property.PropertyId, StringComparison.OrdinalIgnoreCase);

                if (matchesPropNode)
                {
                    if (!string.IsNullOrWhiteSpace(node.Property.TypeHint) &&
                        AutomationTypeDescriptor.TryParse(node.Property.TypeHint, out var hintType) &&
                        hintType is not null)
                    {
                        return hintType;
                    }

                    if (_options.TypeRegistry is not null &&
                        !string.IsNullOrWhiteSpace(node.Property.ServiceId) &&
                        _options.TypeRegistry.TryResolveServicePropertyType(
                            node.Property.ServiceId,
                            node.Property.PropertyId,
                            out var resolvedPropType,
                            out _) &&
                        resolvedPropType is not null)
                    {
                        return resolvedPropType;
                    }

                    return AutomationTypeDescriptor.Object;
                }

                AddError(
                    ExpressionDiagnosticCodes.UnknownOutputReference,
                    $"Property node '{nodeId}' does not expose an output named '{outputName}'.");
                return AutomationTypeDescriptor.Unknown(outputName);
            }

            // 4. Check VariableRead node
            if (string.Equals(node.Kind, GraphNodeKinds.VariableRead, StringComparison.Ordinal) &&
                node.Variable is not null)
            {
                bool matchesVarNode =
                    string.Equals(outputName, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(outputName, GraphPortNames.Output, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(outputName, node.Variable.VariableName, StringComparison.OrdinalIgnoreCase);

                if (matchesVarNode)
                {
                    var resolved = ResolveGraphVariableNodeType(node);
                    return resolved ?? AutomationTypeDescriptor.Object;
                }

                AddError(
                    ExpressionDiagnosticCodes.UnknownOutputReference,
                    $"VariableRead node '{nodeId}' does not expose an output named '{outputName}'.");
                return AutomationTypeDescriptor.Unknown(outputName);
            }

            // 5. Control-flow / return / sequence nodes do not produce typed data outputs unless explicitly declared in Outputs
            if (string.Equals(node.Kind, GraphNodeKinds.Condition, StringComparison.Ordinal) ||
                string.Equals(node.Kind, GraphNodeKinds.Loop, StringComparison.Ordinal) ||
                string.Equals(node.Kind, GraphNodeKinds.Return, StringComparison.Ordinal) ||
                string.Equals(node.Kind, GraphNodeKinds.Sequence, StringComparison.Ordinal))
            {
                AddError(
                    ExpressionDiagnosticCodes.UnknownOutputReference,
                    $"Control-flow node '{nodeId}' (kind '{node.Kind}') does not produce data output '{outputName}'.");
                return AutomationTypeDescriptor.Unknown(outputName);
            }

            if (_options.TypeRegistry is not null)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnknownOutputReference,
                    $"Output '{outputName}' on node '{nodeId}' could not be resolved from node outputs or registered service metadata.");
                return AutomationTypeDescriptor.Unknown(outputName);
            }

            return AutomationTypeDescriptor.Object;
        }

        private bool TryLookupDeclaredVariable(string variableName, out AutomationTypeDescriptor type)
        {
            if (_options.TypeRegistry is not null &&
                _options.TypeRegistry.TryGetVariableType(variableName, out var regType) &&
                regType is not null)
            {
                type = regType;
                return true;
            }

            if (_graphVariableTypes.TryGetValue(variableName, out var graphVarType))
            {
                type = graphVarType;
                return true;
            }

            type = null!;
            return false;
        }

        private AutomationTypeDescriptor? ResolveGraphVariableNodeType(AutomationGraphNode node)
        {
            if (node.Variable is not null &&
                !string.IsNullOrWhiteSpace(node.Variable.TypeHint) &&
                AutomationTypeDescriptor.TryParse(node.Variable.TypeHint, out var hintType) &&
                hintType is not null)
            {
                return hintType;
            }

            if (node.Outputs is not null && node.Outputs.Count > 0)
            {
                return node.Outputs.Values.First();
            }

            if (node.Inputs is not null && node.Inputs.Count > 0)
            {
                return node.Inputs.Values.First();
            }

            if (node.Variable is not null &&
                _options.TypeRegistry is not null &&
                _options.TypeRegistry.TryGetVariableType(node.Variable.VariableName, out var regType) &&
                regType is not null)
            {
                return regType;
            }

            return null;
        }

        private bool IsUntypedObject(AutomationTypeDescriptor type) =>
            _options.TypeRegistry is null &&
            type.Kind == AutomationTypeKind.Primitive &&
            type.TypeId == AutomationTypeIdentifiers.Object &&
            !type.IsNullable;

        private bool IsBooleanOrUntyped(AutomationTypeDescriptor type) =>
            (type.Kind == AutomationTypeKind.Primitive && type.TypeId == AutomationTypeIdentifiers.Boolean) ||
            IsUntypedObject(type);

        private static bool IsNumericPrimitive(AutomationTypeDescriptor type) =>
            type.Kind == AutomationTypeKind.Primitive &&
            (type.TypeId == AutomationTypeIdentifiers.Integer ||
             type.TypeId == AutomationTypeIdentifiers.Long ||
             type.TypeId == AutomationTypeIdentifiers.Double);

        private static bool IsConstantZero(ExpressionNode node)
        {
            while (node is GroupExpression group)
            {
                node = group.InnerExpression;
            }

            if (node is UnaryExpression { Operator: ExpressionUnaryOperator.Negate or ExpressionUnaryOperator.Plus } unary)
            {
                return IsConstantZero(unary.Operand);
            }

            if (node is LiteralExpression literal)
            {
                return literal.Value switch
                {
                    int i => i == 0,
                    long l => l == 0L,
                    double d => d == 0.0,
                    _ => false
                };
            }

            return false;
        }
    }
}
