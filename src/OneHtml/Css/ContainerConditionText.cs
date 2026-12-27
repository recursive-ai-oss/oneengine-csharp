using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>One <c>&lt;container-condition&gt;</c> of an <c>@container</c> prelude as CSSOM serializes it (CSS Conditional 5 §5.4).</summary>
/// <param name="Name">The container name, escaped as an identifier; empty when there is none.</param>
/// <param name="Query">The query in canonical form, unknown parts as written; empty when there is none.</param>
public sealed record ContainerConditionText(string Name, string Query)
{
    /// <summary>The name and the query, as <c>conditionText</c> writes one condition.</summary>
    public override string ToString() => Name.Length == 0 ? Query : Query.Length == 0 ? Name : Name + " " + Query;

    /// <summary>Parses the prelude of <c>@container</c>. Null when it is invalid, which makes the whole rule invalid.</summary>
    /// <param name="prelude">The component values between <c>@container</c> and the block.</param>
    public static IReadOnlyList<ContainerConditionText>? ParseList(ComponentValueList prelude)
    {
        if (ContainerQueryParser.Parse(TokenRange.Of(prelude)) is not { } queries)
        {
            return null;
        }

        var result = new ContainerConditionText[queries.Length];
        for (int i = 0; i < queries.Length; i++)
        {
            ContainerQuery q = queries[i];
            result[i] = new ContainerConditionText(
                q.Name is null ? string.Empty : CssSerializer.SerializeIdentifier(q.Name),
                q.Condition is null ? string.Empty : MediaQueryParser.Serialize(q.Condition));
        }

        return result;
    }
}
