using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class NicknameController : MonoBehaviour
{
    [SerializeField] GameObject dialog;
    [SerializeField] TMP_InputField input;
    [SerializeField] TMP_Text title, description, status, actionText;
    [SerializeField] Button buy, confirm, cancel, close;
    public static NicknameController Instance { get; private set; }
    const byte Query = 0, Purchase = 1, Rename = 2;
    int revision, tickets;
    bool free, fromShop, purchasing, finished;
    int pending = -1;
    float deadline;

    void Awake()
    {
        Instance = this;
        buy.onClick.AddListener(() => Open(true));
        confirm.onClick.AddListener(Submit);
        close.onClick.AddListener(Dismiss);
        cancel.onClick.AddListener(Dismiss);
        dialog.SetActive(false);
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    public bool HandleBack()
    {
        if (!dialog.activeSelf) return false;
        Dismiss();
        return true;
    }

    void Dismiss() => dialog.SetActive(false);

    public void Open(bool shop)
    {
        if (dialog.activeSelf) return;
        fromShop = shop;
        finished = false;
        dialog.SetActive(true);
        dialog.transform.SetAsLastSibling();
        title.text = shop ? "닉네임 변경권" : "닉네임 변경";
        input.text = "";
        input.gameObject.SetActive(false);
        description.text = "";
        actionText.text = "확인";
        Request(Query);
    }

    void Request(byte op)
    {
        confirm.interactable = false;
        pending = op;
        deadline = Time.unscaledTime + 8;
        status.text = "서버 확인 중";
        if (!NetworkManager.Instance || !NetworkManager.Instance.RequestName(op, revision, op == Rename ? input.text : ""))
            Fail();
    }

    void Fail()
    {
        pending = -1;
        status.text = "서버 응답을 확인할 수 없습니다. 다시 열어 보유 상태를 확인하세요.";
        confirm.interactable = false;
    }

    void Update()
    {
        if (pending >= 0 && Time.unscaledTime > deadline) Fail();
    }

    void Submit()
    {
        if (finished) { Dismiss(); return; }
        if (pending >= 0) return;
        if (!purchasing && (input.text.Length < 2 || Encoding.UTF8.GetByteCount(input.text) > 16))
        {
            status.text = "두 글자 이상, 한글은 최대 5자, 영문은 최대 16자까지 입력하세요.";
            return;
        }
        Request(purchasing ? Purchase : Rename);
    }

    public void Receive(byte op, byte result, bool first, int version, int count)
    {
        if (!dialog.activeSelf || pending != op) return;
        pending = -1;
        if (result == 6 || result == 7)
        {
            status.text = result == 7 ? "로비에서 이용할 수 있습니다." : "저장 상태를 확인하지 못했습니다. 다시 시도하세요.";
            return;
        }
        revision = version;
        tickets = count;
        free = first;
        confirm.interactable = true;
        finished = result == 0 && (op == Rename || op == Purchase && fromShop);
        purchasing = fromShop || (!free && tickets == 0);
        title.text = purchasing ? "닉네임 변경권" : "닉네임 변경";
        input.gameObject.SetActive(!purchasing && !finished);
        description.text = $"변경권 {tickets}장 보유   ·   " + (free ? "첫 변경 무료" : "변경 시 1장 사용");
        actionText.text = finished ? "확인" : purchasing ? "1,000코인으로 1장 구매" : free ? "무료로 변경" : "변경권 1장 사용";
        status.text = result switch
        {
            1 => "한글, 영문, 숫자, 밑줄만 사용할 수 있습니다.",
            2 => "이미 사용 중인 닉네임입니다.",
            3 => "코인이 부족합니다.",
            4 => "닉네임 변경권이 필요합니다.",
            5 => "보유 정보가 갱신되었습니다. 다시 확인하세요.",
            _ when op == Purchase => "닉네임 변경권 1장을 구매했습니다.",
            _ when op == Rename => "닉네임을 변경했습니다.",
            _ when purchasing => "구매한 변경권은 프로필에서 사용할 수 있습니다.",
            _ => "한글, 영문, 숫자, 밑줄을 사용하세요. 변경 후에는 되돌릴 수 없습니다."
        };
    }
}
