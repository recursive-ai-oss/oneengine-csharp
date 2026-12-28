# RecursiveAI.OneEngine

The core of the OneEngine browser engine in pure C#: the HTML parser, DOM, CSS parser, selectors and cascade, the node
store, computed style and the change record. No dependency beyond .NET.

The HTML, DOM and CSS types keep their `RecursiveAI.OneHtml` namespaces; the `RecursiveAI.OneHtml` package forwards to
this assembly.
