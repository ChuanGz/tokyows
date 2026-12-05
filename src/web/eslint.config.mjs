import { defineConfig } from "eslint/config";
import reactHooks from "eslint-plugin-react-hooks";
import tseslint from "typescript-eslint";

const sourceRules = {
  rules: {
    "no-comments": {
      create(context) {
        return {
          Program() {
            for (const comment of context.sourceCode.getAllComments()) {
              context.report({ loc: comment.loc, message: "Explain the decision in docs and clarify the code." });
            }
          }
        };
      }
    }
  }
};

export default defineConfig(
  { ignores: ["dist/**", "coverage/**", "node_modules/**"] },
  {
    files: ["**/*.ts", "**/*.tsx", "**/*.mjs"],
    linterOptions: { noInlineConfig: true },
    plugins: { source: sourceRules },
    rules: { "source/no-comments": "error" }
  },
  {
    files: ["**/*.ts", "**/*.tsx"],
    extends: [tseslint.configs.strictTypeChecked],
    languageOptions: { parserOptions: { projectService: true } },
    plugins: { "react-hooks": reactHooks },
    rules: {
      "react-hooks/rules-of-hooks": "error",
      "react-hooks/exhaustive-deps": "error",
      complexity: ["error", 10],
      "max-depth": ["error", 2],
      eqeqeq: "error"
    }
  }
);
