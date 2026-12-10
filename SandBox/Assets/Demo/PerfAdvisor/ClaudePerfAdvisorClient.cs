using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Core;
using Anthropic.Exceptions;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using PerfHud;

namespace Demo.PerfAdvisor
{
    /// <summary>
    /// 성능 HUD의 "AI에게 물어보기"를 Claude API로 처리한다.
    /// 보내는 것은 <see cref="AdvisorReport"/>가 만든 수치 요약뿐이다(씬·오브젝트 이름 없음).
    /// 인증은 이 PC의 <c>ant auth login</c> 또는 환경 변수 ANTHROPIC_API_KEY를 쓴다. 빌드에 키를 넣지 않는다.
    /// </summary>
    public sealed class ClaudePerfAdvisorClient : IPerfAdvisorClient
    {
        public const string Model = "claude-opus-5-5";
        private const int MaxTokens = 8000;

        private AnthropicClient client;

        public async Task<string> AskAsync(string instructions, string report, CancellationToken cancellationToken)
        {
            // 인증 정보가 없으면 여기서 실패한다. 실패는 HUD에 글로 보이도록 예외 메시지를 짧게 바꾼다.
            client ??= new AnthropicClient();

            BetaMessage message;
            try
            {
                message = await client.Beta.Messages.Create(new MessageCreateParams
                {
                    Model = Model,
                    MaxTokens = MaxTokens,
                    // 거절된 요청을 서버가 대체 모델로 다시 처리한다.
                    Betas = new List<ApiEnum<string, AnthropicBeta>> { "server-side-fallback-2026-07-01" },
                    Fallbacks = new Default(),
                    System = instructions,
                    Messages = new List<BetaMessageParam> { new BetaUserMessageParam { Content = report } },
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (AnthropicUnauthorizedException e)
            {
                throw new InvalidOperationException("인증 실패. 터미널에서 'ant auth login'을 하거나 ANTHROPIC_API_KEY를 설정한 뒤 에디터를 다시 여세요.", e);
            }
            catch (AnthropicRateLimitException e)
            {
                throw new InvalidOperationException("요청 한도 초과. 잠시 뒤 다시 물어보세요.", e);
            }
            catch (AnthropicOverloadedException e)
            {
                throw new InvalidOperationException("Claude 서버가 혼잡합니다. 잠시 뒤 다시 물어보세요.", e);
            }
            catch (AnthropicIOException e)
            {
                throw new InvalidOperationException("네트워크 연결 실패.", e);
            }

            var text = new StringBuilder();
            foreach (var block in message.Content)
            {
                if (block.TryPickText(out BetaTextBlock textBlock)) text.Append(textBlock.Text);
            }

            if (text.Length == 0)
            {
                if (message.StopReason == "refusal") return "(Claude가 이 요청에 답하지 않았습니다)";
                if (message.StopReason == "max_tokens") return "(답이 길이 제한에 걸려 잘렸습니다. 다시 물어보세요)";
            }
            return text.ToString();
        }
    }
}
