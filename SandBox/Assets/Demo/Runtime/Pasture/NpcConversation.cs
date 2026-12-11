using System;
using System.Collections.Generic;

namespace Demo.Pasture
{
    /// <summary>
    /// NPC 대화 순서(씬 없이 테스트할 수 있는 부분).
    /// 처음 말을 걸면 인사(greeting)를 차례로 보여 주고, 그다음부터는 잡담(chatter) 한 줄을 고른다.
    /// 잡담은 바로 앞에 한 말을 되풀이하지 않는다.
    /// 앞말(lead, 예: 날씨 인사)이 있으면 인사 앞에 붙이고, 잡담 차례면 잡담 대신 그 말만 한다.
    /// 끝말(tail, 예: 로즈의 "옷 골라 볼래?")이 있으면 언제나 마지막 줄로 붙인다.
    /// </summary>
    public sealed class NpcConversation
    {
        private readonly IReadOnlyList<string> greeting;
        private readonly IReadOnlyList<string> chatter;
        private readonly Random rng;
        private readonly List<string> pages = new();
        private int page = -1;
        private int lastChatter = -1;
        private bool greeted;

        public NpcConversation(IReadOnlyList<string> greeting, IReadOnlyList<string> chatter, Random rng = null)
        {
            this.greeting = greeting ?? Array.Empty<string>();
            this.chatter = chatter ?? Array.Empty<string>();
            this.rng = rng ?? new Random();
        }

        public bool IsOpen => page >= 0 && page < pages.Count;
        public string Current => IsOpen ? pages[page] : null;
        public bool IsLastPage => IsOpen && page == pages.Count - 1;
        public int PageCount => pages.Count;

        /// <summary>대화를 시작한다. 할 말이 없으면 false.</summary>
        public bool Begin() => Begin(null, null);

        /// <summary>앞말·끝말을 붙여 대화를 시작한다(빈 문자열·null이면 안 붙인다). 할 말이 없으면 false.</summary>
        public bool Begin(string lead, string tail)
        {
            pages.Clear();
            page = -1;
            bool hasLead = !string.IsNullOrEmpty(lead);
            if (!greeted && greeting.Count > 0)
            {
                if (hasLead) pages.Add(lead);
                pages.AddRange(greeting);
                greeted = true;
            }
            else if (hasLead)
            {
                pages.Add(lead);
            }
            else if (chatter.Count > 0)
            {
                int i;
                if (chatter.Count == 1 || lastChatter < 0) i = rng.Next(chatter.Count);
                else
                {
                    i = rng.Next(chatter.Count - 1);
                    if (i >= lastChatter) i++; // 앞에 한 말 건너뛰기
                }
                lastChatter = i;
                pages.Add(chatter[i]);
            }
            else if (greeting.Count > 0)
            {
                pages.AddRange(greeting);
            }
            if (!string.IsNullOrEmpty(tail)) pages.Add(tail);
            if (pages.Count == 0) return false;
            page = 0;
            return true;
        }

        /// <summary>다음 줄로. 마지막 줄이었으면 대화를 닫고 false.</summary>
        public bool Advance()
        {
            if (!IsOpen) return false;
            page++;
            if (page < pages.Count) return true;
            End();
            return false;
        }

        public void End()
        {
            page = -1;
            pages.Clear();
        }
    }
}
