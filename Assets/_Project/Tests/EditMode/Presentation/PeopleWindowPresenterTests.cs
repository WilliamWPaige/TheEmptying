using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheEmptying.Modules.People;
using TheEmptying.Presentation.People;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Tests.EditMode.Presentation
{
    /// <summary>R26b: the People window lists everyone sorted by role (Monarch, Advisor, Founder, Commoner), then by name, ordinal.</summary>
    public class PeopleWindowPresenterTests
    {
        private static PersonState MakePerson(string name, PersonRole role)
        {
            return new PersonState(
                "unit.person",
                0.0,
                0.0,
                name,
                PersonSex.Male,
                30,
                role,
                string.Empty,
                new Dictionary<string, int>(),
                new Dictionary<string, int>());
        }

        [Test]
        public void SortForDisplay_OrdersByRoleThenNameOrdinal()
        {
            var people = new List<KeyValuePair<EntityId, PersonState>>
            {
                new KeyValuePair<EntityId, PersonState>(new EntityId(1, 0), MakePerson("Zoe", PersonRole.Commoner)),
                new KeyValuePair<EntityId, PersonState>(new EntityId(2, 0), MakePerson("brandt", PersonRole.Founder)),
                new KeyValuePair<EntityId, PersonState>(new EntityId(3, 0), MakePerson("Anna", PersonRole.Founder)),
                new KeyValuePair<EntityId, PersonState>(new EntityId(4, 0), MakePerson("The Advisor", PersonRole.Advisor)),
                new KeyValuePair<EntityId, PersonState>(new EntityId(5, 0), MakePerson("The Monarch", PersonRole.Monarch)),
            };

            List<string> orderedNames = PeopleWindowPresenter.SortForDisplay(people).Select(row => row.Value.Name).ToList();

            // Ordinal comparison sorts capital letters before lowercase ones, so "Anna" comes before "brandt" within the Founder group.
            CollectionAssert.AreEqual(
                new[] { "The Monarch", "The Advisor", "Anna", "brandt", "Zoe" },
                orderedNames);
        }

        [Test]
        public void SortForDisplay_EmptyInput_ReturnsEmptyList()
        {
            Assert.IsEmpty(PeopleWindowPresenter.SortForDisplay(new List<KeyValuePair<EntityId, PersonState>>()));
        }
    }
}
