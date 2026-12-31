using System.Text;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Ai;

namespace BrewBotApp.Infrastructure.Tests.Ai;

public sealed class ChatCompletionResponseReaderTests
{
    private const string secretCanary = "secret-canary-provider-token-9f8e7d";

    [Fact]
    public async Task ReadStepAsync_decodes_stop_text_reply_unchanged_with_unicode_and_metadata()
    {
        const string content = "  Привет, мир! 🍺 \"quoted\"\nline2  ";
        var json = $$"""
            {
              "id": "chatcmpl-{{ChatCompletionResponseReaderTests.secretCanary}}",
              "object": "chat.completion",
              "created": 1735689600,
              "model": "test-model",
              "system_fingerprint": "fp_123",
              "service_tier": "default",
              "error": null,
              "choices": [
                {
                  "index": 0,
                  "logprobs": null,
                  "finish_reason": "stop",
                  "message": {
                    "role": "assistant",
                    "content": "  Привет, мир! \uD83C\uDF7A \"quoted\"\nline2  ",
                    "refusal": null,
                    "audio": null,
                    "function_call": null,
                    "tool_calls": [],
                    "annotations": [],
                    "Refusal": "additive-not-known-key"
                  }
                }
              ],
              "usage": {
                "prompt_tokens": 12,
                "completion_tokens": 0,
                "total_tokens": 12,
                "prompt_tokens_details": { "cached_tokens": 4 },
                "completion_tokens_details": { "reasoning_tokens": 0 }
              }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadStepAsync(stream);

        Assert.Null(result.Proposal);
        Assert.Equal(content, result.FinalText);
        Assert.Equal(new InventoryTokenUsage(12, 0, InventoryTokenUsageKind.Actual), result.Usage);
    }

    [Fact]
    public async Task ReadDiscoveryAsync_decodes_stop_text_reply_unchanged_with_absent_tool_calls()
    {
        var json = """
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "stop",
                  "message": {
                    "role": "assistant",
                    "content": "  Уточните, какой ингредиент проверить.  "
                  }
                }
              ],
              "usage": {
                "prompt_tokens": 500000,
                "completion_tokens": 500000,
                "total_tokens": 1000000
              }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadDiscoveryAsync(stream);

        Assert.Null(result.SelectedDomain);
        Assert.Equal("  Уточните, какой ингредиент проверить.  ", result.FinalText);
        Assert.Equal(
            new InventoryTokenUsage(500000, 500000, InventoryTokenUsageKind.Actual),
            result.Usage
        );
    }

    [Fact]
    public async Task ReadStepAsync_decodes_stop_reply_with_null_tool_calls()
    {
        var json = """
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "stop",
                  "message": {
                    "role": "assistant",
                    "content": "ok",
                    "tool_calls": null
                  }
                }
              ],
              "usage": { "prompt_tokens": 1, "completion_tokens": 1, "total_tokens": 2 }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadStepAsync(stream);

        Assert.Null(result.Proposal);
        Assert.Equal("ok", result.FinalText);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("null")]
    [InlineData("empty")]
    public async Task ReadStepAsync_returns_proposal_verbatim_for_tool_call_without_reserializing(
        string contentMode
    )
    {
        var contentProperty = contentMode switch
        {
            "null" => "\"content\": null,",
            "empty" => "\"content\": \"\",",
            _ => "",
        };
        const string rawArguments = "  { \"z\" : 1 , \"unknown\" : \"привет\" }  ";
        var json = $$"""
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "tool_calls",
                  "message": {
                    "role": "assistant",
                    {{contentProperty}}
                    "tool_calls": [
                      {
                        "id": "  call_abc_1  ",
                        "type": "function",
                        "extra": { "ok": true },
                        "function": {
                          "name": "unknown_tool_name",
                          "arguments": "  { \"z\" : 1 , \"unknown\" : \"привет\" }  ",
                          "extra_fn": 42
                        }
                      }
                    ]
                  }
                }
              ],
              "usage": { "prompt_tokens": 20, "completion_tokens": 7, "total_tokens": 27 }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadStepAsync(stream);

        Assert.Null(result.FinalText);
        Assert.NotNull(result.Proposal);
        Assert.Equal("  call_abc_1  ", result.Proposal.CallId);
        Assert.Equal("unknown_tool_name", result.Proposal.ToolName);
        Assert.Equal(rawArguments, result.Proposal.ArgumentsJson);
        Assert.Equal(new InventoryTokenUsage(20, 7, InventoryTokenUsageKind.Actual), result.Usage);
    }

    [Fact]
    public async Task ReadStepAsync_passes_malformed_inner_arguments_unchanged()
    {
        var json = """
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "tool_calls",
                  "message": {
                    "role": "assistant",
                    "tool_calls": [
                      {
                        "id": "call_1",
                        "type": "function",
                        "function": {
                          "name": "inventory_get_detailed",
                          "arguments": "{not valid json"
                        }
                      }
                    ]
                  }
                }
              ],
              "usage": { "prompt_tokens": 3, "completion_tokens": 4, "total_tokens": 7 }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadStepAsync(stream);

        Assert.Null(result.FinalText);
        Assert.Equal("call_1", result.Proposal?.CallId);
        Assert.Equal("inventory_get_detailed", result.Proposal?.ToolName);
        Assert.Equal("{not valid json", result.Proposal?.ArgumentsJson);
    }

    [Theory]
    [InlineData("""{"domain":"inventory"}""", "inventory")]
    [InlineData(""" { "\u0064omain" : "\u0069nventory" } """, "inventory")]
    [InlineData("""{"domain":"  canonical  "}""", "  canonical  ")]
    [InlineData("""{"domain":"солод 🍺"}""", "солод 🍺")]
    public async Task ReadDiscoveryAsync_accepts_strict_select_domain_call(
        string innerArguments,
        string expectedDomain
    )
    {
        var escapedArgs = System.Text.Json.JsonEncodedText.Encode(innerArguments).ToString();
        var json = $$"""
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "tool_calls",
                  "message": {
                    "role": "assistant",
                    "content": null,
                    "tool_calls": [
                      {
                        "id": "call_disc_1",
                        "type": "function",
                        "function": {
                          "name": "select_domain",
                          "arguments": "{{escapedArgs}}"
                        }
                      }
                    ]
                  }
                }
              ],
              "usage": { "prompt_tokens": 10, "completion_tokens": 5, "total_tokens": 15 }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadDiscoveryAsync(stream);

        Assert.Null(result.FinalText);
        Assert.Equal(expectedDomain, result.SelectedDomain);
        Assert.Equal(new InventoryTokenUsage(10, 5, InventoryTokenUsageKind.Actual), result.Usage);
    }

    [Fact]
    public async Task ReadDiscoveryAsync_accepts_select_domain_with_valid_surrogate_pair_escape()
    {
        var json = """
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "tool_calls",
                  "message": {
                    "role": "assistant",
                    "tool_calls": [
                      {
                        "id": "call_disc_u",
                        "type": "function",
                        "function": {
                          "name": "select_domain",
                          "arguments": "{\"domain\":\"inv\\uD83C\\uDF7A\"}"
                        }
                      }
                    ]
                  }
                }
              ],
              "usage": { "prompt_tokens": 10, "completion_tokens": 5, "total_tokens": 15 }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadDiscoveryAsync(stream);

        Assert.Null(result.FinalText);
        Assert.Equal("inv🍺", result.SelectedDomain);
    }

    [Theory]
    [InlineData("inventory_get_detailed", """{"domain":"inventory"}""")]
    [InlineData("Select_Domain", """{"domain":"inventory"}""")]
    [InlineData("select_domain ", """{"domain":"inventory"}""")]
    [InlineData("select_domain", """{not json""")]
    [InlineData("select_domain", """[]""")]
    [InlineData("select_domain", "\"inventory\"")]
    [InlineData("select_domain", """{}""")]
    [InlineData("select_domain", """{"domain":""}""")]
    [InlineData("select_domain", """{"domain":"   "}""")]
    [InlineData("select_domain", """{"domain":null}""")]
    [InlineData("select_domain", """{"domain":123}""")]
    [InlineData("select_domain", """{"domain":true}""")]
    [InlineData("select_domain", """{"domain":"inventory","extra":1}""")]
    [InlineData("select_domain", """{"Domain":"inventory"}""")]
    [InlineData("select_domain", """{"domain":"inventory","domain":"canonical"}""")]
    [InlineData("select_domain", """{"domain":"inventory","\u0064omain":"canonical"}""")]
    [InlineData("select_domain", """{"domain":"inventory",}""")]
    [InlineData("select_domain", """{"domain":"inventory"}/*comment*/""")]
    [InlineData("select_domain", """{"domain":"inventory"}{}""")]
    [InlineData("select_domain", """{"domain":"\uD800"}""")]
    public async Task ReadDiscoveryAsync_returns_null_payloads_with_usage_for_invalid_tool_call(
        string toolName,
        string innerArguments
    )
    {
        var json = BuildToolCallEnvelope(toolName, innerArguments);

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadDiscoveryAsync(stream);

        Assert.Null(result.SelectedDomain);
        Assert.Null(result.FinalText);
        Assert.Equal(new InventoryTokenUsage(11, 6, InventoryTokenUsageKind.Actual), result.Usage);
    }

    [Theory]
    [InlineData(
        """{"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"a"}},{"index":1,"finish_reason":"stop","message":{"role":"assistant","content":"b"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[null],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":1,"finish_reason":"stop","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":"0","finish_reason":"stop","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0.0,"finish_reason":"stop","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":-0,"finish_reason":"stop","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"length","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"content_filter","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"STOP","message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":null,"message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"message":{"role":"assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":null}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"user","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"Assistant","content":"a"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"a","refusal":"no"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"a","refusal":""}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"a","audio":{}}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"a","function_call":{"name":"f","arguments":"{}"}}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"   "}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":null}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":["a"]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"a","tool_calls":[{"id":"c","type":"function","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"a","tool_calls":{}}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","content":"hi","tool_calls":[{"id":"c","type":"function","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","content":"   ","tool_calls":[{"id":"c","type":"function","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","content":[],"tool_calls":[{"id":"c","type":"function","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":null}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"c1","type":"function","function":{"name":"f","arguments":"{}"}},{"id":"c2","type":"function","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"c","type":"custom","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"c","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"   ","type":"function","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":1,"type":"function","function":{"name":"f","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"c","type":"function","function":null}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"c","type":"function","function":{"name":"","arguments":"{}"}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"c","type":"function","function":{"name":"f","arguments":"   "}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"c","type":"function","function":{"name":"f","arguments":{}}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    public async Task Both_readers_return_null_payloads_with_intact_usage_for_unusable_choices(
        string json
    )
    {
        var expectedUsage = new InventoryTokenUsage(1, 0, InventoryTokenUsageKind.Actual);

        using var stepStream = Utf8Stream(json);
        var stepResult = await ChatCompletionResponseReader.ReadStepAsync(stepStream);
        Assert.Null(stepResult.Proposal);
        Assert.Null(stepResult.FinalText);
        Assert.Equal(expectedUsage, stepResult.Usage);

        using var discoveryStream = Utf8Stream(json);
        var discoveryResult = await ChatCompletionResponseReader.ReadDiscoveryAsync(
            discoveryStream
        );
        Assert.Null(discoveryResult.SelectedDomain);
        Assert.Null(discoveryResult.FinalText);
        Assert.Equal(expectedUsage, discoveryResult.Usage);
    }

    [Fact]
    public async Task ReadStepAsync_accepts_int32_max_usage_whose_total_tokens_requires_int64()
    {
        var json = """
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "stop",
                  "message": { "role": "assistant", "content": "ok" }
                }
              ],
              "usage": {
                "prompt_tokens": 2147483647,
                "completion_tokens": 2147483647,
                "total_tokens": 4294967294
              }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadStepAsync(stream);

        Assert.Equal("ok", result.FinalText);
        Assert.Equal(
            new InventoryTokenUsage(int.MaxValue, int.MaxValue, InventoryTokenUsageKind.Actual),
            result.Usage
        );
    }

    [Theory]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}]}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":null}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":0,"completion_tokens":1,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":-1,"completion_tokens":1,"total_tokens":0}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1,"completion_tokens":-1,"total_tokens":0}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1,"completion_tokens":-0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":3}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1.0,"completion_tokens":1,"total_tokens":2}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1,"completion_tokens":1e0,"total_tokens":2}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":"1","completion_tokens":1,"total_tokens":2}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1,"completion_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":2147483648,"completion_tokens":0,"total_tokens":2147483648}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1,"completion_tokens":2147483648,"total_tokens":2147483649}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":2147483647,"completion_tokens":2147483647,"total_tokens":9223372036854775808}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"Prompt_Tokens":1,"completion_tokens":1,"total_tokens":2}}"""
    )]
    public async Task ReadStepAsync_rejects_invalid_or_overflowing_usage_with_sanitized_failure(
        string json
    )
    {
        await AssertSanitizedFailureAsync(Utf8Bytes(json));
    }

    [Theory]
    [InlineData(
        """{"error":{"message":"secret-canary-provider-token-9f8e7d"},"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"error":"secret-canary-provider-token-9f8e7d","choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"object":"chat.completion.chunk","choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"object":123,"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData("""{"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}""")]
    [InlineData(
        """{"choices":null,"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"Choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[],"Usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData("""[]""")]
    [InlineData(""" "secret-canary-provider-token-9f8e7d" """)]
    [InlineData("""   """)]
    [InlineData(
        """{"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1},}"""
    )]
    [InlineData(
        """{"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}} {}"""
    )]
    [InlineData(
        """{"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}} /* c */"""
    )]
    [InlineData(
        """{"id":"1","\u0069d":"2","choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[],"usage":{"prompt_tokens":1,"\u0070rompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"meta":{"a":1,"\u0061":2},"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"meta":[{"a":1,"\u0061":2}],"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"length","message":{"role":"assistant","content":"secret-canary-provider-token-9f8e7d"},"x":1,"\u0078":2}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"\uD800"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"\uDC00"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"\uDC00\uD800"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"\uD800A"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"\uD800":1,"choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    [InlineData(
        """{"meta":"\uD800","choices":[],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
    )]
    public async Task Both_readers_reject_malformed_ambiguous_or_error_envelopes_with_redaction(
        string json
    )
    {
        await AssertSanitizedFailureAsync(Utf8Bytes(json));
    }

    [Fact]
    public async Task ReadStepAsync_rejects_invalid_utf8_bytes_and_bom_with_sanitized_failure()
    {
        await AssertSanitizedFailureAsync([0xFF, 0xFE, 0xFD]);
        await AssertSanitizedFailureAsync([0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}']);
        var prefix = Utf8Bytes(
            """{"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"secret-canary-provider-token-9f8e7d"""
        );
        var bad = new byte[prefix.Length + 4];
        prefix.CopyTo(bad, 0);
        bad[prefix.Length] = 0xC3; // truncated 2-byte UTF-8 sequence
        bad[prefix.Length + 1] = (byte)'"';
        bad[prefix.Length + 2] = (byte)'}';
        bad[prefix.Length + 3] = (byte)'}';
        await AssertSanitizedFailureAsync(bad);
    }

    [Fact]
    public async Task ReadStepAsync_accepts_depth_32_and_rejects_depth_33()
    {
        var depth32 = BuildNestedMetaEnvelope(32);
        using (var stream = Utf8Stream(depth32))
        {
            var result = await ChatCompletionResponseReader.ReadStepAsync(stream);
            Assert.Equal("ok", result.FinalText);
        }

        var depth33 = BuildNestedMetaEnvelope(33);
        await AssertSanitizedFailureAsync(Utf8Bytes(depth33));
    }

    [Fact]
    public async Task ReadStepAsync_accepts_distinct_case_property_names()
    {
        var json = """
            {
              "id": "chatcmpl-1",
              "Id": "additive-different-case",
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "stop",
                  "message": { "role": "assistant", "content": "ok" }
                }
              ],
              "usage": { "prompt_tokens": 1, "completion_tokens": 0, "total_tokens": 1 }
            }
            """;

        using var stream = Utf8Stream(json);
        var result = await ChatCompletionResponseReader.ReadStepAsync(stream);

        Assert.Equal("ok", result.FinalText);
    }

    private static string BuildNestedMetaEnvelope(int totalDepth)
    {
        // Root object is depth 1; remaining (totalDepth - 1) levels inside "meta".
        var nestedCount = totalDepth - 1;
        var sb = new StringBuilder();
        sb.Append("""{"meta":""");
        for (var i = 0; i < nestedCount; i++)
        {
            sb.Append("""{"n":""");
        }

        sb.Append("1");
        for (var i = 0; i < nestedCount; i++)
        {
            sb.Append('}');
        }

        sb.Append(
            ""","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}"""
        );
        return sb.ToString();
    }

    private static string BuildToolCallEnvelope(string toolName, string innerArguments)
    {
        var encodedName = System.Text.Json.JsonSerializer.Serialize(toolName);
        var encodedArgs = System.Text.Json.JsonSerializer.Serialize(innerArguments);
        return $$"""
            {
              "choices": [
                {
                  "index": 0,
                  "finish_reason": "tool_calls",
                  "message": {
                    "role": "assistant",
                    "tool_calls": [
                      {
                        "id": "call_1",
                        "type": "function",
                        "function": {
                          "name": {{encodedName}},
                          "arguments": {{encodedArgs}}
                        }
                      }
                    ]
                  }
                }
              ],
              "usage": { "prompt_tokens": 11, "completion_tokens": 6, "total_tokens": 17 }
            }
            """;
    }

    private static async Task AssertSanitizedFailureAsync(byte[] payload)
    {
        using (var stepStream = new MemoryStream(payload, writable: false))
        {
            var ex = await Assert.ThrowsAsync<ChatCompletionResponseException>(() =>
                ChatCompletionResponseReader.ReadStepAsync(stepStream)
            );
            Assert.Null(ex.InnerException);
            Assert.DoesNotContain(
                ChatCompletionResponseReaderTests.secretCanary,
                ex.Message,
                StringComparison.OrdinalIgnoreCase
            );
        }

        using (var discoveryStream = new MemoryStream(payload, writable: false))
        {
            var ex = await Assert.ThrowsAsync<ChatCompletionResponseException>(() =>
                ChatCompletionResponseReader.ReadDiscoveryAsync(discoveryStream)
            );
            Assert.Null(ex.InnerException);
            Assert.DoesNotContain(
                ChatCompletionResponseReaderTests.secretCanary,
                ex.Message,
                StringComparison.OrdinalIgnoreCase
            );
        }
    }

    private static byte[] Utf8Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static MemoryStream Utf8Stream(string text) => new(Utf8Bytes(text), writable: false);
}
