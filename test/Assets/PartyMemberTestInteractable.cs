using System.Collections;
using UnityEngine;

/// <summary>
/// Interact to have a character join the party: they appear, walk to the end of the follow line while the
/// player is frozen, then the player can move again with the new member following.
/// </summary>
public class PartyMemberTestInteractable : Interactable
{
    [SerializeField]
    private PartyDataObject _partyMember;

    [SerializeField, Tooltip("Where the character appears before walking over. Uses this object's position if empty.")]
    private Transform _spawnPoint;

    private bool hasJoined;

    protected override void HandleInteraction()
    {
        StartCoroutine(JoinRoutine());
    }

    private IEnumerator JoinRoutine()
    {
        Party party = Party.Instance;

        if (hasJoined || _partyMember == null || party == null || party.IsInParty(_partyMember))
        {
            if (party == null) Debug.LogError($"[{nameof(PartyMemberTestInteractable)}] No Party exists. Start the game from the Bootstrap scene.");
            isInteracting = false;
            yield break;
        }

        // Freeze the player while the character walks over
        if (!GameManager.Instance.ChangeGameState(GameManager.EGameState.Cutscene))
        {
            isInteracting = false;
            yield break;
        }

        hasJoined = true;

        Vector3 spawnPosition = _spawnPoint != null ? _spawnPoint.position : transform.position;
        FieldPartyMember member = Instantiate(_partyMember.DefaultPrefab, spawnPosition, Quaternion.identity);
        member.name = _partyMember.DefaultPrefab.name;

        yield return party.JoinPartyRoutine(member);

        GameManager.Instance.ChangeGameState(GameManager.EGameState.Playing);
        isInteracting = false;
    }
}
