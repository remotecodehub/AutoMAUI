using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Deterministic, reflection-free evaluator for AutoMAUI <see cref="ExpressionNode"/> ASTs (Issue #11).
/// Never invokes C# scripting, Roslyn, dynamic code generation, or CLR reflection.
/// </summary>
public static class ExpressionEvaluator
{
    /// <summary>
    /// Parses, optionally type-checks, and evaluates the specified expression string against the given context.
    /// </summary>
    public static ExpressionEvaluationResult Evaluate(
        string? expressionText,
        IExpressionEvaluationContext? context = null,
        ExpressionValidationOptions? validationOptions = null)
    {
        string? targetPath = validationOptions?.TargetPath;
        var parseResult = ExpressionParser.Parse(expressionText, targetPath);
        if (!parseResult.IsValid || parseResult.Expression is null)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.SyntaxError,
                parseResult.Diagnostics);
        }

        if (validationOptions is not null)
        {
            var typeCheck = ExpressionTypeChecker.Validate(parseResult.Expression, validationOptions);
            if (!typeCheck.IsValid)
            {
                var failureKind = typeCheck.Diagnostics.Any(d => d.Code == ExpressionDiagnosticCodes.ExpressionDivisionByZero)
                    ? ExpressionEvaluationFailureKind.DivisionByZero
                    : ExpressionEvaluationFailureKind.TypeError;

                return ExpressionEvaluationResult.Failure(failureKind, typeCheck.Diagnostics);
            }
        }

        return Evaluate(parseResult.Expression, context, targetPath);
    }

    /// <summary>
    /// Evaluates a parsed <see cref="ExpressionNode"/> AST against the specified <see cref="IExpressionEvaluationContext"/>.
    /// </summary>
    public static ExpressionEvaluationResult Evaluate(
        ExpressionNode expression,
        IExpressionEvaluationContext? context = null,
        string? targetPath = null)
    {
        ArgumentNullException.ThrowIfNull(expression);
        context ??= ExpressionEvaluationContext.Empty;

        return EvaluateNode(expression, context, targetPath);
    }

    private static ExpressionEvaluationResult EvaluateNode(
        ExpressionNode node,
        IExpressionEvaluationContext context,
        string? targetPath)
    {
        return node switch
        {
            LiteralExpression literal => EvaluateLiteral(literal, targetPath),
            VariableReferenceExpression varRef => EvaluateVariable(varRef, context, targetPath),
            NodeOutputReferenceExpression nodeOutRef => EvaluateNodeOutput(nodeOutRef, context, targetPath),
            PropertyAccessExpression propAccess => EvaluatePropertyAccess(propAccess, context, targetPath),
            UnaryExpression unary => EvaluateUnary(unary, context, targetPath),
            BinaryExpression binary => EvaluateBinary(binary, context, targetPath),
            GroupExpression group => EvaluateNode(group.InnerExpression, context, targetPath),
            _ => ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.EvaluationError,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationFailed,
                    $"Unsupported expression AST node kind '{node.Kind}'.",
                    targetPath))
        };
    }

    private static PackageDiagnostic CreateError(string code, string message, string? targetPath) =>
        new(code, message, DiagnosticSeverity.Error, targetPath);

    private static ExpressionEvaluationResult EvaluateLiteral(
        LiteralExpression literal,
        string? targetPath)
    {
        if (literal.LiteralType is null ||
            literal.LiteralType.Kind == AutomationTypeKind.Void ||
            literal.LiteralType.Kind == AutomationTypeKind.Unknown)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.TypeError,
                CreateError(
                    ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                    $"Literal expression has invalid type '{literal.LiteralType?.TypeId}'.",
                    targetPath));
        }

        if (literal.LiteralType.Kind == AutomationTypeKind.Null || literal.Value is null)
        {
            return ExpressionEvaluationResult.Success(ExpressionValue.Null);
        }

        return ExpressionEvaluationResult.Success(new ExpressionValue(literal.Value, literal.LiteralType));
    }

    private static ExpressionEvaluationResult EvaluateVariable(
        VariableReferenceExpression varRef,
        IExpressionEvaluationContext context,
        string? targetPath)
    {
        if (!ExpressionLexer.IsValidIdentifier(varRef.VariableName))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.SyntaxError,
                CreateError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Variable identifier '{varRef.VariableName}' is not valid.",
                    targetPath));
        }

        if (!context.TryResolveVariable(varRef.VariableName, out var value))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.ContextValueNotFound,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationContextValueNotFound,
                    $"Variable '{varRef.VariableName}' was not found in the evaluation context.",
                    targetPath));
        }

        return ExpressionEvaluationResult.Success(value);
    }

    private static ExpressionEvaluationResult EvaluateNodeOutput(
        NodeOutputReferenceExpression nodeOutRef,
        IExpressionEvaluationContext context,
        string? targetPath)
    {
        if (!ExpressionLexer.IsValidIdentifier(nodeOutRef.NodeId) ||
            !ExpressionLexer.IsValidIdentifier(nodeOutRef.OutputName))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.SyntaxError,
                CreateError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Node output reference '{nodeOutRef.NodeId}.{nodeOutRef.OutputName}' has an invalid identifier.",
                    targetPath));
        }

        if (!context.TryResolveNodeOutput(nodeOutRef.NodeId, nodeOutRef.OutputName, out var value))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.ContextValueNotFound,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationContextValueNotFound,
                    $"Output '{nodeOutRef.OutputName}' for node '{nodeOutRef.NodeId}' was not found in the evaluation context.",
                    targetPath));
        }

        return ExpressionEvaluationResult.Success(value);
    }

    private static ExpressionEvaluationResult EvaluatePropertyAccess(
        PropertyAccessExpression propAccess,
        IExpressionEvaluationContext context,
        string? targetPath)
    {
        if (!ExpressionLexer.IsValidIdentifier(propAccess.PropertyName))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.SyntaxError,
                CreateError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Property identifier '{propAccess.PropertyName}' is not valid.",
                    targetPath));
        }

        // Support shorthand "<nodeId>.<outputName>" when <nodeId> is not a variable in context
        // but is registered as a node output in context
        if (propAccess.Target is VariableReferenceExpression rootIdent &&
            !context.TryResolveVariable(rootIdent.VariableName, out _) &&
            context.TryResolveNodeOutput(rootIdent.VariableName, propAccess.PropertyName, out var shorthandOutVal))
        {
            return ExpressionEvaluationResult.Success(shorthandOutVal);
        }

        var targetResult = EvaluateNode(propAccess.Target, context, targetPath);
        if (!targetResult.IsSuccess || targetResult.TypedValue is null)
        {
            return targetResult;
        }

        var targetVal = targetResult.TypedValue;
        if (targetVal.IsNull)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.NullReference,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationNullReference,
                    $"Cannot access property '{propAccess.PropertyName}' because target expression '{propAccess.Target}' evaluated to null.",
                    targetPath));
        }

        if (targetVal.Type.Kind is AutomationTypeKind.Primitive or AutomationTypeKind.Collection &&
            targetVal.Value is not (ExpressionStructuredValue or IReadOnlyDictionary<string, ExpressionValue> or IReadOnlyDictionary<string, object?>))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.TypeError,
                CreateError(
                    ExpressionDiagnosticCodes.InvalidPropertyAccessTarget,
                    $"Cannot access property '{propAccess.PropertyName}' on value of type '{targetVal.Type}'.",
                    targetPath));
        }

        if (!context.TryResolveProperty(targetVal, propAccess.PropertyName, out var propVal))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.ContextValueNotFound,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationContextValueNotFound,
                    $"Property '{propAccess.PropertyName}' was not found on target value of type '{targetVal.Type}'.",
                    targetPath));
        }

        return ExpressionEvaluationResult.Success(propVal);
    }

    private static ExpressionEvaluationResult EvaluateUnary(
        UnaryExpression unary,
        IExpressionEvaluationContext context,
        string? targetPath)
    {
        var operandResult = EvaluateNode(unary.Operand, context, targetPath);
        if (!operandResult.IsSuccess || operandResult.TypedValue is null)
        {
            return operandResult;
        }

        var operand = operandResult.TypedValue;
        if (operand.IsNull)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.NullReference,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationNullReference,
                    $"Unary operator '{unary.Operator.ToSymbol()}' cannot be evaluated on a null operand.",
                    targetPath));
        }

        switch (unary.Operator)
        {
            case ExpressionUnaryOperator.Not:
                if (operand.Value is bool b)
                {
                    return ExpressionEvaluationResult.Success(ExpressionValue.FromBool(!b));
                }
                return ExpressionEvaluationResult.Failure(
                    ExpressionEvaluationFailureKind.TypeError,
                    CreateError(
                        ExpressionDiagnosticCodes.IncompatibleExpressionOperator,
                        $"Logical negation operator '!' requires a 'bool' value, but found '{operand.Type}'.",
                        targetPath));

            case ExpressionUnaryOperator.Negate:
                try
                {
                    return operand.Value switch
                    {
                        int i => ExpressionEvaluationResult.Success(ExpressionValue.FromInt(checked(-i))),
                        long l => ExpressionEvaluationResult.Success(ExpressionValue.FromLong(checked(-l))),
                        double d => ExpressionEvaluationResult.Success(ExpressionValue.FromDouble(-d)),
                        _ => ExpressionEvaluationResult.Failure(
                            ExpressionEvaluationFailureKind.TypeError,
                            CreateError(
                                ExpressionDiagnosticCodes.IncompatibleExpressionOperator,
                                $"Unary operator '-' requires a numeric value ('int', 'long', or 'double'), but found '{operand.Type}'.",
                                targetPath))
                    };
                }
                catch (OverflowException)
                {
                    return ExpressionEvaluationResult.Failure(
                        ExpressionEvaluationFailureKind.EvaluationError,
                        CreateError(
                            ExpressionDiagnosticCodes.EvaluationFailed,
                            $"Numeric overflow while negating value '{operand.Value}'.",
                            targetPath));
                }

            case ExpressionUnaryOperator.Plus:
                return operand.Value switch
                {
                    int i => ExpressionEvaluationResult.Success(ExpressionValue.FromInt(i)),
                    long l => ExpressionEvaluationResult.Success(ExpressionValue.FromLong(l)),
                    double d => ExpressionEvaluationResult.Success(ExpressionValue.FromDouble(d)),
                    _ => ExpressionEvaluationResult.Failure(
                        ExpressionEvaluationFailureKind.TypeError,
                        CreateError(
                            ExpressionDiagnosticCodes.IncompatibleExpressionOperator,
                            $"Unary operator '+' requires a numeric value ('int', 'long', or 'double'), but found '{operand.Type}'.",
                            targetPath))
                };

            default:
                return ExpressionEvaluationResult.Failure(
                    ExpressionEvaluationFailureKind.EvaluationError,
                    CreateError(
                        ExpressionDiagnosticCodes.UnknownExpressionOperator,
                        $"Unsupported unary operator '{unary.Operator}'.",
                        targetPath));
        }
    }

    private static ExpressionEvaluationResult EvaluateBinary(
        BinaryExpression binary,
        IExpressionEvaluationContext context,
        string? targetPath)
    {
        if (binary.Operator.IsLogical())
        {
            return EvaluateLogicalBinary(binary, context, targetPath);
        }

        var leftResult = EvaluateNode(binary.Left, context, targetPath);
        if (!leftResult.IsSuccess || leftResult.TypedValue is null)
        {
            return leftResult;
        }

        var rightResult = EvaluateNode(binary.Right, context, targetPath);
        if (!rightResult.IsSuccess || rightResult.TypedValue is null)
        {
            return rightResult;
        }

        var left = leftResult.TypedValue;
        var right = rightResult.TypedValue;

        if (binary.Operator.IsEquality())
        {
            return EvaluateEqualityBinary(binary.Operator, left, right, targetPath);
        }

        if (binary.Operator.IsComparison())
        {
            return EvaluateComparisonBinary(binary.Operator, left, right, targetPath);
        }

        if (binary.Operator.IsArithmetic())
        {
            return EvaluateArithmeticBinary(binary.Operator, left, right, targetPath);
        }

        return ExpressionEvaluationResult.Failure(
            ExpressionEvaluationFailureKind.EvaluationError,
            CreateError(
                ExpressionDiagnosticCodes.UnknownExpressionOperator,
                $"Unsupported binary operator '{binary.Operator}'.",
                targetPath));
    }

    private static ExpressionEvaluationResult EvaluateLogicalBinary(
        BinaryExpression binary,
        IExpressionEvaluationContext context,
        string? targetPath)
    {
        var leftResult = EvaluateNode(binary.Left, context, targetPath);
        if (!leftResult.IsSuccess || leftResult.TypedValue is null)
        {
            return leftResult;
        }

        var left = leftResult.TypedValue;
        if (left.IsNull)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.NullReference,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationNullReference,
                    $"Logical operator '{binary.Operator.ToSymbol()}' cannot be evaluated on a null left operand.",
                    targetPath));
        }

        if (left.Value is not bool leftBool)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.TypeError,
                CreateError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Logical operator '{binary.Operator.ToSymbol()}' requires 'bool' operands, but left operand evaluated to '{left.Type}'.",
                    targetPath));
        }

        // Deterministic short-circuit evaluation
        if (binary.Operator == ExpressionBinaryOperator.LogicalAnd && !leftBool)
        {
            return ExpressionEvaluationResult.Success(ExpressionValue.FromBool(false));
        }

        if (binary.Operator == ExpressionBinaryOperator.LogicalOr && leftBool)
        {
            return ExpressionEvaluationResult.Success(ExpressionValue.FromBool(true));
        }

        var rightResult = EvaluateNode(binary.Right, context, targetPath);
        if (!rightResult.IsSuccess || rightResult.TypedValue is null)
        {
            return rightResult;
        }

        var right = rightResult.TypedValue;
        if (right.IsNull)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.NullReference,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationNullReference,
                    $"Logical operator '{binary.Operator.ToSymbol()}' cannot be evaluated on a null right operand.",
                    targetPath));
        }

        if (right.Value is not bool rightBool)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.TypeError,
                CreateError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Logical operator '{binary.Operator.ToSymbol()}' requires 'bool' operands, but right operand evaluated to '{right.Type}'.",
                    targetPath));
        }

        bool finalResult = binary.Operator == ExpressionBinaryOperator.LogicalAnd
            ? leftBool && rightBool
            : leftBool || rightBool;

        return ExpressionEvaluationResult.Success(ExpressionValue.FromBool(finalResult));
    }

    private static ExpressionEvaluationResult EvaluateEqualityBinary(
        ExpressionBinaryOperator op,
        ExpressionValue left,
        ExpressionValue right,
        string? targetPath)
    {
        bool isEqual;

        if (left.IsNull && right.IsNull)
        {
            isEqual = true;
        }
        else if (left.IsNull || right.IsNull)
        {
            isEqual = false;
        }
        else if (IsNumericValue(left.Value) && IsNumericValue(right.Value))
        {
            if (left.Value is double || right.Value is double)
            {
                double ld = ConvertToDouble(left.Value!);
                double rd = ConvertToDouble(right.Value!);
                isEqual = ld == rd;
            }
            else if (left.Value is long || right.Value is long)
            {
                long ll = ConvertToLong(left.Value!);
                long rl = ConvertToLong(right.Value!);
                isEqual = ll == rl;
            }
            else
            {
                isEqual = (int)left.Value! == (int)right.Value!;
            }
        }
        else if (left.Value is string ls && right.Value is string rs)
        {
            isEqual = string.Equals(ls, rs, StringComparison.Ordinal);
        }
        else if (left.Value is bool lb && right.Value is bool rb)
        {
            isEqual = lb == rb;
        }
        else if (left.Value is DateTimeOffset ldt && right.Value is DateTimeOffset rdt)
        {
            isEqual = ldt == rdt;
        }
        else if (left.Type.Kind == right.Type.Kind &&
                 string.Equals(left.Type.TypeId, right.Type.TypeId, StringComparison.Ordinal))
        {
            isEqual = Equals(left.Value, right.Value);
        }
        else
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.TypeError,
                CreateError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Equality operator '{op.ToSymbol()}' cannot compare incompatible runtime types '{left.Type}' and '{right.Type}'.",
                    targetPath));
        }

        bool result = op == ExpressionBinaryOperator.Equal ? isEqual : !isEqual;
        return ExpressionEvaluationResult.Success(ExpressionValue.FromBool(result));
    }

    private static ExpressionEvaluationResult EvaluateComparisonBinary(
        ExpressionBinaryOperator op,
        ExpressionValue left,
        ExpressionValue right,
        string? targetPath)
    {
        if (left.IsNull || right.IsNull)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.NullReference,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationNullReference,
                    $"Comparison operator '{op.ToSymbol()}' cannot be evaluated on null operand(s).",
                    targetPath));
        }

        int cmp;
        if (IsNumericValue(left.Value) && IsNumericValue(right.Value))
        {
            if (left.Value is double || right.Value is double)
            {
                double ld = ConvertToDouble(left.Value!);
                double rd = ConvertToDouble(right.Value!);
                cmp = ld.CompareTo(rd);
            }
            else if (left.Value is long || right.Value is long)
            {
                long ll = ConvertToLong(left.Value!);
                long rl = ConvertToLong(right.Value!);
                cmp = ll.CompareTo(rl);
            }
            else
            {
                cmp = ((int)left.Value!).CompareTo((int)right.Value!);
            }
        }
        else if (left.Value is DateTimeOffset ldt && right.Value is DateTimeOffset rdt)
        {
            cmp = ldt.CompareTo(rdt);
        }
        else
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.TypeError,
                CreateError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Comparison operator '{op.ToSymbol()}' cannot compare values of type '{left.Type}' and '{right.Type}'.",
                    targetPath));
        }

        bool result = op switch
        {
            ExpressionBinaryOperator.LessThan => cmp < 0,
            ExpressionBinaryOperator.LessThanOrEqual => cmp <= 0,
            ExpressionBinaryOperator.GreaterThan => cmp > 0,
            ExpressionBinaryOperator.GreaterThanOrEqual => cmp >= 0,
            _ => false
        };

        return ExpressionEvaluationResult.Success(ExpressionValue.FromBool(result));
    }

    private static ExpressionEvaluationResult EvaluateArithmeticBinary(
        ExpressionBinaryOperator op,
        ExpressionValue left,
        ExpressionValue right,
        string? targetPath)
    {
        if (left.IsNull || right.IsNull)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.NullReference,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationNullReference,
                    $"Arithmetic operator '{op.ToSymbol()}' cannot be evaluated on null operand(s).",
                    targetPath));
        }

        if (op == ExpressionBinaryOperator.Add && left.Value is string ls && right.Value is string rs)
        {
            return ExpressionEvaluationResult.Success(ExpressionValue.FromString(ls + rs));
        }

        if (!IsNumericValue(left.Value) || !IsNumericValue(right.Value))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.TypeError,
                CreateError(
                    ExpressionDiagnosticCodes.IncompatibleExpressionOperands,
                    $"Arithmetic operator '{op.ToSymbol()}' cannot be applied to values of type '{left.Type}' and '{right.Type}'.",
                    targetPath));
        }

        // Check division or modulo by zero before performing operation
        if (op is ExpressionBinaryOperator.Divide or ExpressionBinaryOperator.Modulo &&
            IsZeroNumericValue(right.Value!))
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.DivisionByZero,
                CreateError(
                    ExpressionDiagnosticCodes.ExpressionDivisionByZero,
                    $"Division or modulo by zero encountered while evaluating '{op.ToSymbol()}'.",
                    targetPath));
        }

        try
        {
            if (left.Value is double || right.Value is double)
            {
                double ld = ConvertToDouble(left.Value!);
                double rd = ConvertToDouble(right.Value!);
                double res = op switch
                {
                    ExpressionBinaryOperator.Add => ld + rd,
                    ExpressionBinaryOperator.Subtract => ld - rd,
                    ExpressionBinaryOperator.Multiply => ld * rd,
                    ExpressionBinaryOperator.Divide => ld / rd,
                    ExpressionBinaryOperator.Modulo => ld % rd,
                    _ => throw new InvalidOperationException()
                };

                if (double.IsNaN(res) || double.IsInfinity(res))
                {
                    return ExpressionEvaluationResult.Failure(
                        ExpressionEvaluationFailureKind.EvaluationError,
                        CreateError(
                            ExpressionDiagnosticCodes.EvaluationFailed,
                            $"Floating-point arithmetic operation '{op.ToSymbol()}' produced a non-finite result.",
                            targetPath));
                }

                return ExpressionEvaluationResult.Success(ExpressionValue.FromDouble(res));
            }

            if (left.Value is long || right.Value is long)
            {
                long ll = ConvertToLong(left.Value!);
                long rl = ConvertToLong(right.Value!);
                long res = op switch
                {
                    ExpressionBinaryOperator.Add => checked(ll + rl),
                    ExpressionBinaryOperator.Subtract => checked(ll - rl),
                    ExpressionBinaryOperator.Multiply => checked(ll * rl),
                    ExpressionBinaryOperator.Divide => checked(ll / rl),
                    ExpressionBinaryOperator.Modulo => checked(ll % rl),
                    _ => throw new InvalidOperationException()
                };

                return ExpressionEvaluationResult.Success(ExpressionValue.FromLong(res));
            }

            int li = (int)left.Value!;
            int ri = (int)right.Value!;
            int intRes = op switch
            {
                ExpressionBinaryOperator.Add => checked(li + ri),
                ExpressionBinaryOperator.Subtract => checked(li - ri),
                ExpressionBinaryOperator.Multiply => checked(li * ri),
                ExpressionBinaryOperator.Divide => checked(li / ri),
                ExpressionBinaryOperator.Modulo => checked(li % ri),
                _ => throw new InvalidOperationException()
            };

            return ExpressionEvaluationResult.Success(ExpressionValue.FromInt(intRes));
        }
        catch (OverflowException)
        {
            return ExpressionEvaluationResult.Failure(
                ExpressionEvaluationFailureKind.EvaluationError,
                CreateError(
                    ExpressionDiagnosticCodes.EvaluationFailed,
                    $"Integer overflow encountered while evaluating '{op.ToSymbol()}'.",
                    targetPath));
        }
    }

    private static bool IsNumericValue(object? val) =>
        val is int or long or double;

    private static bool IsZeroNumericValue(object val) => val switch
    {
        int i => i == 0,
        long l => l == 0L,
        double d => d == 0.0,
        _ => false
    };

    private static long ConvertToLong(object val) => val switch
    {
        int i => i,
        long l => l,
        _ => throw new InvalidOperationException()
    };

    private static double ConvertToDouble(object val) => val switch
    {
        int i => i,
        long l => l,
        double d => d,
        _ => throw new InvalidOperationException()
    };
}
